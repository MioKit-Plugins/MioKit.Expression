<script setup>
import { computed, ref, watch } from 'vue';
import { scriptLabels, useExpressionStore } from '@/store/useExpressionStore';
import { useBridgeService, useBridgeServiceEvent } from '@/composables/useDotnetBridge';
import { Button } from '@/components/ui/button';
import { ResizableHandle, ResizablePanel, ResizablePanelGroup } from '@/components/ui/resizable';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import McpGuideDialog from '@/components/expression/McpGuideDialog.vue';
import {
  BuiltInScriptDialog,
  EditorToolbar,
  LogSection,
  MonacoEditor,
  SettingsSection,
  TestSection,
} from '@/components/expression';
import {
  ArrowRightIcon, BracesIcon, CableIcon, CalculatorIcon, FileCodeIcon,
  FlaskConicalIcon, ListIcon, SettingsIcon, TriangleAlertIcon,
} from 'lucide-vue-next';

const service = useBridgeService('ExpressionService');
const store = useExpressionStore();
const activeTab = ref('test');
const showReference = ref(false);
const showMcpGuide = ref(false);
const initialized = ref(false);
const serviceReady = computed(() => !service._loading && !service._error && !!service._service);
const lineCount = computed(() => store.code ? store.code.split(/\r?\n/).length : 1);
const characterCount = computed(() => store.code.length);
const editorLanguages = ['lua', 'javascript'];
const tabSelectionClass = 'data-[state=active]:border-primary/20 dark:data-[state=active]:border-primary/35 dark:data-[state=active]:bg-primary/15';

store.bindService(service);
useBridgeServiceEvent(service, 'LogEmitted', store.addBridgeLog);
useBridgeServiceEvent(service, 'ConfigurationChanged', store.noticeConfigurationChanged);

watch(serviceReady, async (ready) => {
  if (!ready || initialized.value) return;
  initialized.value = true;
  await store.loadInitialData();
}, { immediate: true });
</script>

<template>
  <main class="expression-workbench flex h-dvh flex-col gap-4 overflow-hidden px-4 py-4 lg:gap-5 lg:px-6 lg:py-5">
    <div v-if="service._error" class="m-auto max-w-lg rounded-xl border border-destructive/30 bg-card p-6 text-center shadow-sm">
      <div class="mx-auto mb-3 flex size-10 items-center justify-center rounded-full bg-destructive/10 text-destructive">!</div>
      <h1 class="font-semibold">表达式服务加载失败</h1>
      <p class="mt-2 text-sm text-muted-foreground">{{ service._error }}</p>
    </div>
    <div v-else-if="service._loading || (store.isLoading && !store.hasLoadedSettings)" class="m-auto flex flex-col items-center gap-3 text-sm text-muted-foreground">
      <div class="size-7 animate-spin rounded-full border-2 border-primary/20 border-t-primary" />
      <span>正在加载表达式编辑器…</span>
    </div>
    <div v-else-if="store.loadError" class="m-auto max-w-lg rounded-xl border border-destructive/30 bg-card p-6 text-center shadow-sm">
      <h1 class="font-semibold">表达式配置加载失败</h1>
      <p class="mt-2 text-sm text-muted-foreground">{{ store.loadError }}</p>
      <Button class="mt-4" variant="outline" @click="store.loadInitialData">重试</Button>
    </div>
    <template v-else>
      <EditorToolbar @check-script="activeTab = 'test'" />

      <section
        aria-labelledby="expression-mcp-title"
        class="expression-mcp-banner flex shrink-0 flex-wrap items-center justify-between gap-x-5 gap-y-3 rounded-xl border border-primary/20 px-4 py-3.5 lg:px-5"
      >
        <div class="flex min-w-0 items-center gap-3.5">
          <div class="grid size-10 shrink-0 place-items-center rounded-lg bg-primary/10 text-primary">
            <CableIcon aria-hidden="true" class="size-5" />
          </div>
          <div class="min-w-0">
            <h2 id="expression-mcp-title" class="text-base font-semibold">Host MCP</h2>
            <ul class="mt-1 flex flex-wrap gap-x-5 gap-y-1 text-sm text-low-text">
              <li class="flex items-center gap-1.5"><CalculatorIcon aria-hidden="true" class="size-3.5 text-primary" />计算表达式</li>
              <li class="flex items-center gap-1.5"><ListIcon aria-hidden="true" class="size-3.5 text-primary" />查询可用函数</li>
              <li class="flex items-center gap-1.5"><BracesIcon aria-hidden="true" class="size-3.5 text-primary" />检查和应用 Lua 脚本</li>
            </ul>
          </div>
        </div>
        <McpGuideDialog v-model:open="showMcpGuide">
          <template #trigger>
            <Button variant="outline" class="border-primary/25 bg-card text-primary hover:bg-primary/10 hover:text-primary">
              MCP 使用指南
              <ArrowRightIcon aria-hidden="true" class="size-4" />
            </Button>
          </template>
        </McpGuideDialog>
      </section>

      <div
        v-if="store.hasConflict"
        role="status"
        class="flex shrink-0 flex-wrap items-center justify-between gap-2 rounded-xl border border-warning/35 bg-warning/10 px-4 py-2.5"
      >
        <div class="flex min-w-56 flex-1 items-start gap-2.5 text-sm leading-relaxed">
          <TriangleAlertIcon aria-hidden="true" class="mt-0.5 size-4 shrink-0" />
          <p>配置已在其他地方更新。加载新版本会保留本地已修改的字段，请核对后再应用。</p>
        </div>
        <Button size="sm" variant="outline" :disabled="store.isBusy" @click="store.reloadSettings">加载新版本</Button>
      </div>

      <ResizablePanelGroup direction="horizontal" class="min-h-0 flex-1">
        <ResizablePanel :default-size="65" :min-size="38">
          <section aria-label="脚本编辑" class="flex h-full min-w-0 flex-col overflow-hidden rounded-xl border bg-card shadow-xs">
            <Tabs v-model="store.activeLanguage" class="min-h-0 flex-1 gap-0">
              <div class="flex min-h-14 shrink-0 flex-wrap items-center justify-between gap-2 border-b px-3 py-2 lg:px-4">
                <TabsList aria-label="脚本语言" class="h-9">
                  <TabsTrigger value="lua" class="px-3" :class="tabSelectionClass">Lua（推荐）</TabsTrigger>
                  <TabsTrigger value="javascript" class="px-3" :class="tabSelectionClass">JavaScript（即将停用）</TabsTrigger>
                </TabsList>
                <Button variant="ghost" class="text-low-text" @click="showReference = true">
                  <FileCodeIcon aria-hidden="true" class="size-4" />
                  脚本参考
                </Button>
              </div>
              <TabsContent
                v-for="language in editorLanguages"
                :key="language"
                :value="language"
                force-mount
                class="mt-0 flex min-h-0 flex-1 flex-col data-[state=inactive]:hidden"
              >
                <div v-if="language === 'javascript'" class="shrink-0 border-b px-3 py-3 lg:px-4">
                  <div
                    role="note"
                    class="flex flex-wrap items-start justify-between gap-2.5 rounded-lg border border-warning/35 bg-warning/10 px-3.5 py-3"
                  >
                    <div class="flex min-w-52 flex-1 items-start gap-2.5">
                      <TriangleAlertIcon aria-hidden="true" class="mt-0.5 size-[17px] shrink-0 text-amber-700 dark:text-amber-300" />
                      <div>
                        <p class="text-sm font-semibold">JavaScript 脚本将在后续版本停用</p>
                        <p class="mt-1 text-[13px] leading-5 text-low-text">
                          请尽快迁移到 Lua。MCP 不提供 JavaScript 源码或配置管理，已应用的 JavaScript 函数仍可参与 MCP 带脚本计算。
                        </p>
                      </div>
                    </div>
                    <Button size="sm" variant="outline" @click="store.activeLanguage = 'lua'">打开 Lua 配置</Button>
                  </div>
                </div>
                <div
                  v-else-if="!store.settings.scriptEnabled || !store.settings.luaScriptEnabled"
                  class="flex shrink-0 flex-wrap items-center justify-between gap-2 border-b bg-muted/40 px-4 py-2.5 text-sm"
                >
                  <p>启用脚本函数和 Lua 脚本并应用后，即可调用这些 Lua 函数。</p>
                  <Button size="sm" variant="outline" @click="activeTab = 'settings'">打开全局设置</Button>
                </div>
                <p v-else-if="!store.getCode('lua').trim()" class="shrink-0 border-b bg-muted/35 px-4 py-2.5 text-sm text-low-text">
                  Lua 脚本需要返回函数表。可从「脚本参考」中的示例开始。
                </p>
                <div class="min-h-0 flex-1 bg-background">
                  <MonacoEditor
                    :language="language"
                    :model-value="store.getCode(language)"
                    :read-only="store.isApplying || store.isLoading"
                    :diagnostic="store.activeLanguage === language ? store.activeCheck : null"
                    @update:model-value="store.setCode(language, $event)"
                  />
                </div>
              </TabsContent>
            </Tabs>
            <footer class="flex h-9 shrink-0 items-center justify-between border-t bg-card px-4 text-xs text-low-text">
              <span class="font-medium">{{ scriptLabels[store.activeLanguage] }}</span>
              <div class="flex items-center gap-4 font-mono tabular-nums">
                <span>{{ lineCount }} 行</span>
                <span>{{ characterCount }} 字符</span>
              </div>
            </footer>
          </section>
        </ResizablePanel>

        <ResizableHandle with-handle class="w-3 bg-transparent text-low-text lg:w-4" aria-label="调整编辑区宽度" />

        <ResizablePanel :default-size="35" :min-size="28">
          <aside aria-label="试算与设置" class="h-full min-w-0 overflow-hidden rounded-xl border bg-card shadow-xs">
            <Tabs v-model="activeTab" class="flex h-full min-h-0 flex-col gap-0">
              <div class="flex min-h-14 shrink-0 items-center border-b px-3 py-2 lg:px-4">
                <TabsList aria-label="辅助面板" class="grid h-9 w-full grid-cols-2">
                  <TabsTrigger value="test" :class="tabSelectionClass"><FlaskConicalIcon aria-hidden="true" class="size-4" />脚本测试</TabsTrigger>
                  <TabsTrigger value="settings" :class="tabSelectionClass"><SettingsIcon aria-hidden="true" class="size-4" />全局设置</TabsTrigger>
                </TabsList>
              </div>
              <TabsContent value="test" force-mount class="mt-0 flex min-h-0 flex-1 flex-col overflow-hidden data-[state=inactive]:hidden">
                <div class="min-h-0 flex-1 overflow-y-auto"><TestSection /></div>
                <div class="h-[clamp(7.25rem,31%,13rem)] shrink-0 border-t"><LogSection /></div>
              </TabsContent>
              <TabsContent value="settings" class="mt-0 min-h-0 flex-1 overflow-auto">
                <SettingsSection :service="service" />
              </TabsContent>
            </Tabs>
          </aside>
        </ResizablePanel>
      </ResizablePanelGroup>
      <BuiltInScriptDialog v-model:open="showReference" />
    </template>
  </main>
</template>
