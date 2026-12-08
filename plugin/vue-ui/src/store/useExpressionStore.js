import { defineStore } from 'pinia';
import { computed, reactive, ref, shallowRef } from 'vue';
import { toast } from 'vue-sonner';

export const scriptLabels = {
  lua: 'Lua',
  javascript: 'JavaScript',
  builtin_lua: '内置 Lua',
};

const defaults = {
  scriptContent: '',
  luaScriptContent: '',
  decimalPrecision: 10,
  useThousandsSeparator: false,
  scriptEnabled: true,
  javaScriptEnabled: false,
  luaScriptEnabled: true,
};

function pick(value, camelName, pascalName) {
  return value?.[camelName] ?? value?.[pascalName];
}

function readRevision(payload) {
  const revision = pick(payload, 'revision', 'Revision');
  return Number.isSafeInteger(revision) ? revision : null;
}

function readSettings(payload) {
  if (readRevision(payload) === null) throw new Error('未读到已保存配置的版本');
  return Object.fromEntries(Object.entries(defaults).map(([key, fallback]) => {
    const pascalName = key[0].toUpperCase() + key.slice(1);
    return [key, pick(payload, key, pascalName) ?? fallback];
  }));
}

const sourceFields = { lua: 'luaScriptContent', javascript: 'scriptContent' };

export const useExpressionStore = defineStore('expression', () => {
  const settings = reactive({ ...defaults });
  const savedSettings = shallowRef(null);
  const revision = ref(null);
  const latestRevision = ref(null);
  const saveConflict = ref(false);
  const needsApplyRetry = ref(false);
  const activeLanguage = ref('lua');
  const references = reactive({ lua: '', javascript: '' });
  const checks = reactive({ lua: null, javascript: null });
  const tests = reactive({ lua: null, javascript: null });
  const appliedFunctions = shallowRef(null);
  const logs = ref([]);
  const loadError = ref('');
  const functionsError = ref('');
  const isLoading = ref(false);
  const isLoadingFunctions = ref(false);
  const isChecking = ref(false);
  const isApplying = ref(false);
  const isCalculating = ref(false);

  let serviceStore = null;
  let logId = 0;
  let functionLoadId = 0;

  const code = computed(() => getCode(activeLanguage.value));
  const hasLoadedSettings = computed(() => savedSettings.value !== null);
  const activeCheck = computed(() => {
    const check = checks[activeLanguage.value];
    return check?.source === code.value ? check : null;
  });
  const hasUnsavedChanges = computed(() => savedSettings.value !== null
    && Object.keys(defaults).some((key) => settings[key] !== savedSettings.value[key]));
  const hasConflict = computed(() => saveConflict.value
    || (revision.value !== null && latestRevision.value !== null && latestRevision.value > revision.value));
  const isBusy = computed(() => (
    isLoading.value || isChecking.value || isApplying.value || isCalculating.value
  ));

  function bindService(service) {
    serviceStore = service;
  }

  function requireMethods() {
    if (!serviceStore || serviceStore._loading || serviceStore._error) {
      throw new Error(serviceStore?._error || '表达式服务尚未就绪');
    }
    return serviceStore.Methods;
  }

  function rememberSaved(next, nextRevision) {
    savedSettings.value = next;
    revision.value = nextRevision;
    saveConflict.value = false;
    needsApplyRetry.value = false;
  }

  function reportError(title, error) {
    const message = error?.message ?? String(error);
    addLog('error', message);
    toast.error(title, { description: message });
    return message;
  }

  async function loadInitialData() {
    if (isLoading.value || hasLoadedSettings.value) return;
    isLoading.value = true;
    try {
      const methods = requireMethods();
      const [payload, javaScriptReference, luaReference] = await Promise.all([
        methods.GetWorkbenchSettings(),
        methods.GetBuiltInScript(),
        methods.GetLuaReference(),
      ]);
      const next = readSettings(payload);
      Object.assign(settings, next);
      rememberSaved(next, readRevision(payload));
      activeLanguage.value = next.javaScriptEnabled && next.scriptContent.trim()
        ? 'javascript'
        : 'lua';
      references.javascript = javaScriptReference || '';
      references.lua = luaReference || '';
      loadError.value = '';
      void refreshFunctions();
    } catch (error) {
      loadError.value = reportError('加载配置失败', error);
    } finally {
      isLoading.value = false;
    }
  }

  function noticeConfigurationChanged(payload) {
    const nextRevision = readRevision(payload);
    if (nextRevision !== null && (latestRevision.value === null || nextRevision > latestRevision.value)) {
      latestRevision.value = nextRevision;
    }
  }

  async function reloadSettings() {
    if (isBusy.value || !hasLoadedSettings.value) return;
    isLoading.value = true;
    try {
      const payload = await requireMethods().GetWorkbenchSettings();
      const next = readSettings(payload);
      const previous = savedSettings.value;
      for (const key of Object.keys(defaults)) {
        if (settings[key] === previous[key]) settings[key] = next[key];
      }
      rememberSaved(next, readRevision(payload));
      loadError.value = '';
      toast.success(hasUnsavedChanges.value ? '已加载新版本并保留本地修改' : '已加载新版本');
      void refreshFunctions();
    } catch (error) {
      loadError.value = reportError('加载新版本失败', error);
    } finally {
      isLoading.value = false;
    }
  }

  function setCode(language, value) {
    settings[sourceFields[language]] = value || '';
  }

  function getCode(language) {
    return settings[sourceFields[language]];
  }

  async function refreshFunctions() {
    const loadId = ++functionLoadId;
    isLoadingFunctions.value = true;
    try {
      const functions = await requireMethods().ListFunctions();
      if (loadId !== functionLoadId) return;
      appliedFunctions.value = functions.map((item) => ({
        name: pick(item, 'name', 'Name'),
        source: pick(item, 'source', 'Source'),
        isEffective: !!pick(item, 'isEffective', 'IsEffective'),
      }));
      functionsError.value = '';
    } catch (error) {
      if (loadId === functionLoadId) functionsError.value = error?.message ?? String(error);
    } finally {
      if (loadId === functionLoadId) isLoadingFunctions.value = false;
    }
  }

  function requestFunctionsRefresh() {
    if (isLoadingFunctions.value || isLoading.value || isApplying.value) return;
    return refreshFunctions();
  }

  function addLog(level, message, timestamp = null) {
    const date = timestamp ? new Date(timestamp) : new Date();
    logs.value.push({
      id: ++logId,
      timestamp: Number.isNaN(date.getTime()) ? new Date().toLocaleTimeString() : date.toLocaleTimeString(),
      level: level || 'info',
      message: message || '',
    });
  }

  function addBridgeLog(payload) {
    addLog(
      pick(payload, 'level', 'Level') || 'info',
      pick(payload, 'message', 'Message') || '',
      pick(payload, 'timestamp', 'Timestamp'),
    );
  }

  function clearLogs() {
    logs.value = [];
  }

  async function checkScript() {
    if (isBusy.value) return;
    const language = activeLanguage.value;
    const source = code.value;
    isChecking.value = true;
    try {
      const result = await requireMethods().CheckScript(language, source);
      const success = !!pick(result, 'success', 'Success');
      const message = pick(result, 'message', 'Message') || (success ? '脚本检查通过' : '脚本检查失败');
      checks[language] = {
        source,
        success,
        message,
        functions: pick(result, 'functions', 'Functions') ?? [],
        line: pick(result, 'line', 'Line'),
        column: pick(result, 'column', 'Column'),
      };

      const output = pick(result, 'output', 'Output');
      if (output) addLog('info', output);
      if (success) toast.success(message);
      else toast.error('脚本检查失败', { description: message });
    } catch (error) {
      const message = reportError('脚本检查失败', error);
      checks[language] = { source, success: false, message, functions: [] };
    } finally {
      isChecking.value = false;
    }
  }

  async function applySettings() {
    if (isBusy.value || hasConflict.value || (!hasUnsavedChanges.value && !needsApplyRetry.value)) return;
    const submitted = { ...settings };
    isApplying.value = true;
    try {
      const result = await requireMethods().ApplyWorkbenchSettings(
        submitted.scriptContent,
        submitted.luaScriptContent,
        submitted.decimalPrecision,
        submitted.useThousandsSeparator,
        submitted.scriptEnabled,
        submitted.javaScriptEnabled,
        submitted.luaScriptEnabled,
        revision.value,
      );
      const saved = !!pick(result, 'saved', 'Saved');
      const success = !!pick(result, 'success', 'Success');
      const message = pick(result, 'message', 'Message') || (success ? '配置已保存' : '配置保存失败');
      if (saved) {
        const nextRevision = readRevision(result);
        if (nextRevision === null) throw new Error('未读到保存后的配置版本');
        rememberSaved(submitted, nextRevision);
        needsApplyRetry.value = !success;
        void refreshFunctions();
      }
      if (pick(result, 'conflict', 'Conflict')) {
        saveConflict.value = true;
        noticeConfigurationChanged(result);
      }
      if (success) toast.success(message);
      else if (saved) toast.warning(message);
      else toast.error('应用失败', { description: message });
    } catch (error) {
      reportError('应用失败', error);
    } finally {
      isApplying.value = false;
    }
  }

  async function testScript(expression) {
    const input = expression?.trim();
    if (!input || isBusy.value) return;
    const language = activeLanguage.value;
    const source = code.value;
    isCalculating.value = true;
    try {
      const result = await requireMethods().TestScript(
        language,
        source,
        input,
        settings.decimalPrecision,
        settings.useThousandsSeparator,
      );
      tests[language] = {
        source,
        expression: input,
        success: !!pick(result, 'success', 'Success'),
        result: pick(result, 'result', 'Result') || '',
        error: pick(result, 'error', 'Error') || '',
      };
    } catch (error) {
      const message = error?.message ?? String(error);
      tests[language] = { source, expression: input, success: false, result: '', error: message };
      addLog('error', message);
    } finally {
      isCalculating.value = false;
    }
  }

  return {
    settings,
    activeLanguage,
    code,
    references,
    activeCheck,
    hasLoadedSettings,
    tests,
    appliedFunctions,
    logs,
    loadError,
    functionsError,
    isLoading,
    isLoadingFunctions,
    isChecking,
    isApplying,
    isCalculating,
    hasUnsavedChanges,
    hasConflict,
    needsApplyRetry,
    isBusy,
    bindService,
    loadInitialData,
    noticeConfigurationChanged,
    reloadSettings,
    getCode,
    setCode,
    requestFunctionsRefresh,
    addBridgeLog,
    clearLogs,
    checkScript,
    applySettings,
    testScript,
  };
});
