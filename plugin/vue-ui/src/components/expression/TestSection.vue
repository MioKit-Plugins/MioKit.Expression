<script setup>
import { computed, nextTick, reactive, ref } from 'vue';
import { scriptLabels, useExpressionStore } from '@/store/useExpressionStore';
import { useDelayedProgress } from '@/composables/useDelayedProgress';
import { Input } from '@/components/ui/input';
import { Button } from '@/components/ui/button';
import { Badge } from '@/components/ui/badge';
import { Label } from '@/components/ui/label';
import { CheckCircle2Icon, LoaderCircleIcon, PlayIcon, RefreshCwIcon, XCircleIcon } from 'lucide-vue-next';

const store = useExpressionStore();
const expressionInput = ref(null);
const testInputs = reactive({ lua: '1 + 2 * 3', javascript: '1 + 2 * 3' });
const expression = computed({
  get: () => testInputs[store.activeLanguage],
  set: (value) => { testInputs[store.activeLanguage] = value; },
});
const testResult = computed(() => {
  const result = store.tests[store.activeLanguage];
  return result?.source === store.code ? result : null;
});
const checkResult = computed(() => store.activeCheck);
const calculateProgress = useDelayedProgress(() => store.isCalculating);
const refreshProgress = useDelayedProgress(() => store.isLoadingFunctions);

function calculate() {
  return store.testScript(expression.value);
}

async function selectFunction(name) {
  expression.value = `${name}()`;
  await nextTick();
  const input = expressionInput.value?.$el;
  input?.focus();
  input?.setSelectionRange(name.length + 1, name.length + 1);
}
</script>

<template>
  <div class="min-w-0 p-4">
    <form class="space-y-2.5" @submit.prevent="calculate">
      <div class="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-1">
        <Label for="expression-input" class="text-sm font-semibold">试算表达式</Label>
        <p id="expression-draft" class="text-xs text-muted-foreground">
          使用当前 {{ scriptLabels[store.activeLanguage] }} 草稿
        </p>
      </div>
      <div class="flex gap-2">
        <Input
          id="expression-input"
          ref="expressionInput"
          v-model="expression"
          aria-describedby="expression-draft"
          class="h-10 min-w-0 flex-1 bg-background font-mono text-sm md:text-sm"
          placeholder="1 + 2 * 3"
          autocomplete="off"
          spellcheck="false"
        />
        <Button type="submit" class="h-10 shrink-0 px-3 aria-disabled:opacity-60"
          :aria-disabled="!expression.trim() || store.isBusy" :aria-busy="store.isCalculating">
          <span aria-hidden="true" class="grid size-4 shrink-0 place-items-center">
            <LoaderCircleIcon v-if="calculateProgress" class="size-4 motion-safe:animate-spin" />
            <PlayIcon v-else class="size-4" />
          </span>
          运行
        </Button>
      </div>
    </form>

    <p role="status" class="sr-only">{{ calculateProgress ? '正在计算…' : '' }}</p>
    <div role="status" aria-atomic="true" :aria-busy="store.isCalculating">
      <section
        v-if="testResult"
        class="mt-4 overflow-hidden rounded-lg border px-3.5 py-3"
        :class="testResult.success ? 'border-primary/20 bg-primary/5' : 'border-destructive/25 bg-destructive/5'"
      >
        <div class="flex items-center gap-2 text-xs font-medium">
          <CheckCircle2Icon v-if="testResult.success" aria-hidden="true" class="size-4 shrink-0 text-primary" />
          <XCircleIcon v-else aria-hidden="true" class="size-4 shrink-0 text-destructive" />
          <span class="shrink-0">{{ testResult.success ? '计算结果' : '计算失败' }}</span>
          <code class="min-w-0 truncate text-muted-foreground" :title="testResult.expression">{{ testResult.expression }}</code>
        </div>
        <div class="mt-2 max-h-28 overflow-y-auto whitespace-pre-wrap [overflow-wrap:anywhere] [scrollbar-gutter:stable]">
          <code v-if="testResult.success" class="text-xl leading-snug font-semibold tabular-nums">{{ testResult.result }}</code>
          <p v-else class="text-sm leading-relaxed text-destructive">{{ testResult.error }}</p>
        </div>
      </section>
    </div>

    <section v-if="checkResult" class="mt-4 space-y-2 border-t pt-3">
      <h3 class="text-sm font-semibold">草稿检查</h3>
      <p class="text-sm leading-relaxed [overflow-wrap:anywhere]" :class="checkResult.success ? 'text-muted-foreground' : 'text-destructive'">
        {{ checkResult.message }}
        <span v-if="checkResult.line">
          （第 {{ checkResult.line }} 行<span v-if="checkResult.column">，第 {{ checkResult.column }} 列</span>）
        </span>
      </p>
      <div v-if="checkResult.functions.length" class="flex flex-wrap gap-2">
        <Button
          v-for="name in checkResult.functions"
          :key="name"
          variant="outline"
          size="sm"
          class="h-8 max-w-full bg-background font-mono text-xs"
          :title="name"
          :aria-label="`试算函数 ${name}`"
          @click="selectFunction(name)"
        ><span class="truncate">{{ name }}()</span></Button>
      </div>
    </section>

    <section aria-labelledby="applied-functions-heading" class="mt-4 space-y-2 border-t pt-3">
      <div class="flex items-center gap-2">
        <h3 id="applied-functions-heading" class="text-sm font-semibold">已应用函数</h3>
        <span v-if="store.appliedFunctions !== null" class="text-xs tabular-nums text-muted-foreground">
          {{ store.appliedFunctions.length }} 个
        </span>
        <Button type="button" variant="ghost" size="icon-sm" class="ml-auto aria-disabled:opacity-60"
          aria-label="刷新函数" title="刷新函数"
          :aria-disabled="store.isLoadingFunctions || store.isLoading || store.isApplying"
          :aria-busy="store.isLoadingFunctions" @click="store.requestFunctionsRefresh">
          <RefreshCwIcon aria-hidden="true" class="size-4"
            :class="{ 'motion-safe:animate-spin': refreshProgress && (store.appliedFunctions !== null || store.functionsError) }" />
        </Button>
      </div>
      <div
        role="region"
        aria-label="函数列表"
        :aria-busy="store.isLoadingFunctions"
        :tabindex="store.appliedFunctions !== null ? 0 : undefined"
        class="max-h-44 min-h-6 overflow-y-auto focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-ring [scrollbar-gutter:stable]"
        :class="{ 'rounded-lg border bg-background': store.appliedFunctions?.length }"
      >
        <ul v-if="store.appliedFunctions?.length" class="divide-y">
          <li
            v-for="item in store.appliedFunctions"
            :key="`${item.source}:${item.name}`"
            class="flex flex-wrap items-center justify-between gap-x-2 gap-y-1 px-3 py-2 text-xs"
          >
            <code class="min-w-0 text-[13px] [overflow-wrap:anywhere]">{{ item.name }}()</code>
            <div class="flex items-center gap-1.5">
              <span class="text-muted-foreground">{{ scriptLabels[item.source] ?? item.source }}</span>
              <Badge :variant="item.isEffective ? 'secondary' : 'outline'" class="font-normal">
                {{ item.isEffective ? '生效' : '被覆盖' }}
              </Badge>
            </div>
          </li>
        </ul>
        <p v-else-if="store.appliedFunctions !== null" class="text-sm text-muted-foreground">当前没有生效的脚本函数。</p>
        <p v-else-if="refreshProgress && !store.functionsError" class="text-sm text-muted-foreground">正在读取函数…</p>
      </div>
      <p v-if="store.functionsError" role="status" class="text-sm text-destructive [overflow-wrap:anywhere]">
        {{ store.functionsError }}
      </p>
    </section>
  </div>
</template>
