<script setup>
import { computed, nextTick, reactive, ref } from 'vue';
import { scriptLabels, useExpressionStore } from '@/store/useExpressionStore';
import { Input } from '@/components/ui/input';
import { Button } from '@/components/ui/button';
import { Badge } from '@/components/ui/badge';
import { Label } from '@/components/ui/label';
import { CheckCircle2Icon, LoaderCircleIcon, PlayIcon, XCircleIcon } from 'lucide-vue-next';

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
          class="h-10 flex-1 bg-background font-mono text-sm md:text-sm"
          placeholder="1 + 2 * 3"
          autocomplete="off"
          spellcheck="false"
        />
        <Button type="submit" class="h-10 shrink-0 px-3" :disabled="!expression.trim() || store.isBusy">
          <LoaderCircleIcon v-if="store.isCalculating" aria-hidden="true" class="size-4 animate-spin" />
          <PlayIcon v-else aria-hidden="true" class="size-4" />
          {{ store.isCalculating ? '计算中' : '运行' }}
        </Button>
      </div>
    </form>

    <div role="status" aria-atomic="true" :aria-busy="store.isCalculating">
      <section
        v-if="testResult"
        class="mt-4 overflow-hidden rounded-lg border px-3.5 py-3"
        :class="testResult.success ? 'border-border bg-muted/35' : 'border-destructive/25 bg-destructive/5'"
      >
        <div class="flex items-center gap-2 text-xs font-medium">
          <CheckCircle2Icon v-if="testResult.success" aria-hidden="true" class="size-4 shrink-0 text-primary" />
          <XCircleIcon v-else aria-hidden="true" class="size-4 shrink-0 text-destructive" />
          <span class="shrink-0">{{ testResult.success ? '计算结果' : '计算失败' }}</span>
          <code class="min-w-0 truncate text-muted-foreground" :title="testResult.expression">{{ testResult.expression }}</code>
        </div>
        <div class="mt-2 max-h-28 overflow-y-auto whitespace-pre-wrap [overflow-wrap:anywhere]">
          <code v-if="testResult.success" class="text-2xl leading-tight font-semibold tabular-nums">{{ testResult.result }}</code>
          <p v-else class="text-sm leading-relaxed text-destructive">{{ testResult.error }}</p>
        </div>
      </section>
    </div>

    <section v-if="checkResult" class="mt-4 space-y-2 border-t pt-3.5">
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

    <section class="mt-4 space-y-2 border-t pt-3.5">
      <h3 id="applied-functions-heading" class="text-sm font-semibold">已应用函数</h3>
      <p v-if="store.hasConflict" class="text-sm text-muted-foreground">加载新配置后可查看当前函数。</p>
      <p v-else-if="store.isLoadingFunctions" class="text-sm text-muted-foreground">正在读取函数…</p>
      <div v-else-if="store.functionsError" class="space-y-1.5">
        <p class="text-sm text-destructive [overflow-wrap:anywhere]">{{ store.functionsError }}</p>
        <Button variant="outline" size="sm" @click="store.refreshFunctions">重试</Button>
      </div>
      <ul
        v-else-if="store.appliedFunctions.length"
        aria-labelledby="applied-functions-heading"
        tabindex="0"
        class="max-h-44 divide-y overflow-y-auto rounded-lg border bg-background focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-ring"
      >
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
      <p v-else class="text-sm text-muted-foreground">当前没有生效的脚本函数。</p>
    </section>
  </div>
</template>
