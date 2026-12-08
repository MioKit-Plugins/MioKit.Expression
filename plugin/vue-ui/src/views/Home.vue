<script setup>
import { computed, ref, watch } from 'vue';
import { scriptLabels, useExpressionStore } from '@/store/useExpressionStore';
import { useBridgeService, useBridgeServiceEvent } from '@/composables/useDotnetBridge';
import { useDelayedProgress } from '@/composables/useDelayedProgress';
import { Button } from '@/components/ui/button';
import { ResizableHandle, ResizablePanel, ResizablePanelGroup } from '@/components/ui/resizable';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { Tooltip, TooltipContent, TooltipProvider, TooltipTrigger } from '@/components/ui/tooltip';
import {
  BuiltInScriptDialog,
  EditorToolbar,
  LogSection,
  MonacoEditor,
  SettingsSection,
  TestSection,
} from '@/components/expression';
import { FileCodeIcon, FlaskConicalIcon, RefreshCwIcon, SettingsIcon, TriangleAlertIcon } from 'lucide-vue-next';

const service = useBridgeService('ExpressionService');
const store = useExpressionStore();
const activeTab = ref('test');
const showReference = ref(false);
const initialized = ref(false);
const serviceReady = computed(() => !service._loading && !service._error && !!service._service);
const initialPending = computed(() => !store.hasLoadedSettings && (service._loading || store.isLoading));
const initialProgress = useDelayedProgress(initialPending);
const reloadProgress = useDelayedProgress(() => store.hasLoadedSettings && store.isLoading);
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
  <main class="expression-workbench flex h-dvh flex-col gap-3 overflow-hidden p-3 lg:gap-4 lg:p-5">
    <div v-if="service._error" class="m-auto max-w-lg rounded-xl border border-destructive/30 bg-card p-6 text-center shadow-sm">
      <div class="mx-auto mb-3 flex size-10 items-center justify-center rounded-full bg-destructive/10 text-destructive">!</div>
      <h1 class="font-semibold">表达式服务加载失败</h1>
      <p class="mt-2 text-sm text-muted-foreground">{{ service._error }}</p>
    </div>
    <section v-else-if="!store.hasLoadedSettings" aria-label="表达式配置" :aria-busy="initialPending"
      class="grid min-h-0 flex-1 place-items-center">
      <div v-if="store.loadError" class="max-w-lg rounded-xl border border-destructive/30 bg-card p-6 text-center shadow-sm">
        <h1 class="font-semibold">表达式配置加载失败</h1>
        <p role="status" class="mt-2 text-sm text-muted-foreground">{{ store.loadError }}</p>
        <Button class="mt-4 aria-disabled:opacity-60" variant="outline" :aria-disabled="initialPending"
          :aria-busy="initialPending" @click="store.loadInitialData">
          <RefreshCwIcon aria-hidden="true" class="size-4" :class="{ 'motion-safe:animate-spin': initialProgress }" />
          重试
        </Button>
      </div>
      <div v-else-if="initialProgress" role="status" class="flex flex-col items-center gap-3 text-sm text-muted-foreground">
        <div class="size-7 rounded-full border-2 border-primary/20 border-t-primary motion-safe:animate-spin" />
        <span>正在加载表达式编辑器…</span>
      </div>
    </section>
    <template v-else>
      <EditorToolbar @check-script="activeTab = 'test'" />

      <div
        v-if="store.hasConflict"
        role="status"
        class="flex shrink-0 flex-wrap items-center justify-between gap-2 rounded-xl border border-warning/35 bg-warning/10 px-4 py-2.5"
      >
        <div class="flex min-w-56 flex-1 items-start gap-2.5 text-sm leading-relaxed">
          <TriangleAlertIcon aria-hidden="true" class="mt-0.5 size-4 shrink-0" />
          <p v-if="store.loadError" class="text-destructive">加载新版本失败。{{ store.loadError }}</p>
          <p v-else>配置已在其他地方更新。加载新版本会保留本地已修改的字段，请核对后再应用。</p>
        </div>
        <Button size="sm" variant="outline" class="aria-disabled:opacity-60" :aria-disabled="store.isBusy"
          :aria-busy="store.isLoading" @click="store.reloadSettings">
          <RefreshCwIcon aria-hidden="true" class="size-4" :class="{ 'motion-safe:animate-spin': reloadProgress }" />
          加载新版本
        </Button>
      </div>

      <ResizablePanelGroup direction="horizontal" class="min-h-0 flex-1">
        <ResizablePanel :default-size="65" :min-size="38">
          <section aria-label="脚本编辑" class="flex h-full min-w-0 flex-col overflow-hidden rounded-xl border bg-card shadow-xs">
            <Tabs v-model="store.activeLanguage" class="min-h-0 flex-1 gap-0">
              <div class="flex min-h-12 shrink-0 flex-wrap items-center justify-between gap-2 border-b px-3 py-1.5">
                <TabsList aria-label="脚本语言" class="h-9">
                  <TabsTrigger value="lua" class="px-3" :class="tabSelectionClass">Lua（推荐）</TabsTrigger>
                  <TabsTrigger value="javascript" class="px-3" :class="tabSelectionClass">JavaScript</TabsTrigger>
                </TabsList>
                <div class="ml-auto flex shrink-0 items-center gap-1">
                  <div v-if="store.activeLanguage === 'javascript' || !store.settings.scriptEnabled || !store.settings.luaScriptEnabled" class="grid size-8 shrink-0 place-items-center">
                    <TooltipProvider :delay-duration="150">
                      <Tooltip v-if="store.activeLanguage === 'javascript'">
                        <TooltipTrigger as-child>
                          <span
                            role="img"
                            aria-label="JavaScript 即将停用"
                            tabindex="0"
                            class="grid size-8 place-items-center rounded-md bg-warning text-warning-foreground focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
                          >
                            <TriangleAlertIcon aria-hidden="true" class="size-4" />
                          </span>
                        </TooltipTrigger>
                        <TooltipContent side="bottom" align="end" class="max-w-72 text-left leading-relaxed">
                          <p class="font-semibold">JavaScript 脚本将在后续版本停用</p>
                          <p class="mt-1">请迁移到 Lua。MCP 不提供 JavaScript 源码或配置管理，已应用的 JavaScript 函数仍可参与 MCP 带脚本计算。</p>
                        </TooltipContent>
                      </Tooltip>
                      <Tooltip v-else-if="!store.settings.scriptEnabled || !store.settings.luaScriptEnabled">
                        <TooltipTrigger as-child>
                          <Button variant="ghost" size="icon-sm" aria-label="打开全局设置" @click="activeTab = 'settings'">
                            <SettingsIcon aria-hidden="true" class="size-4" />
                          </Button>
                        </TooltipTrigger>
                        <TooltipContent side="bottom" align="end" class="max-w-72 text-left leading-relaxed">
                          在全局设置中启用脚本函数和 Lua 脚本并应用后，即可调用这些 Lua 函数。
                        </TooltipContent>
                      </Tooltip>
                    </TooltipProvider>
                  </div>
                  <Button variant="ghost" size="sm" class="text-low-text" @click="showReference = true">
                    <FileCodeIcon aria-hidden="true" class="size-4" />
                    脚本参考
                  </Button>
                </div>
              </div>
              <TabsContent
                v-for="language in editorLanguages"
                :key="language"
                :value="language"
                force-mount
                class="mt-0 flex min-h-0 flex-1 flex-col data-[state=inactive]:hidden"
              >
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
            <footer class="flex h-7 shrink-0 items-center justify-between border-t bg-muted/30 px-3 text-xs text-low-text">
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
              <div class="flex min-h-12 shrink-0 items-center border-b px-3 py-1.5">
                <TabsList aria-label="辅助面板" class="grid h-9 w-full grid-cols-2">
                  <TabsTrigger value="test" :class="tabSelectionClass"><FlaskConicalIcon aria-hidden="true" class="size-4" />脚本测试</TabsTrigger>
                  <TabsTrigger value="settings" :class="tabSelectionClass"><SettingsIcon aria-hidden="true" class="size-4" />全局设置</TabsTrigger>
                </TabsList>
              </div>
              <TabsContent value="test" force-mount class="mt-0 flex min-h-0 flex-1 flex-col overflow-hidden data-[state=inactive]:hidden">
                <div class="min-h-0 flex-1 overflow-y-auto [scrollbar-gutter:stable]"><TestSection /></div>
                <div class="h-[clamp(7.5rem,31%,13rem)] shrink-0 border-t"><LogSection /></div>
              </TabsContent>
              <TabsContent value="settings" force-mount class="mt-0 min-h-0 flex-1 overflow-auto [scrollbar-gutter:stable] data-[state=inactive]:hidden">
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
