<script setup>
import { computed } from 'vue';
import { useExpressionStore } from '@/store/useExpressionStore';
import { Button } from '@/components/ui/button';
import { Spinner } from '@/components/ui/spinner';
import { Tooltip, TooltipContent, TooltipProvider, TooltipTrigger } from '@/components/ui/tooltip';
import { BracesIcon, CheckCircle2Icon, RefreshCwIcon, SaveIcon } from 'lucide-vue-next';

const emit = defineEmits(['check-script']);
const store = useExpressionStore();
const canApply = computed(() => store.hasUnsavedChanges || store.needsApplyRetry);
const status = computed(() => {
  if (store.hasConflict) return '有配置更新';
  if (store.hasUnsavedChanges) return '有未保存更改';
  if (store.needsApplyRetry) return '已保存，脚本加载失败';
  return '';
});
const applyLabel = computed(() => {
  if (store.isApplying) return '应用中';
  if (store.hasUnsavedChanges || store.hasConflict) return '应用更改';
  return store.needsApplyRetry ? '重试加载' : '已保存';
});

function checkScript() {
  emit('check-script');
  return store.checkScript();
}
</script>

<template>
  <TooltipProvider>
    <header class="flex shrink-0 flex-wrap items-center justify-between gap-x-6 gap-y-3">
      <div class="flex min-w-0 items-center gap-3.5">
        <div class="grid size-11 shrink-0 place-items-center rounded-xl border border-primary/20 bg-primary/10 text-primary sm:size-12">
          <BracesIcon aria-hidden="true" class="size-6" />
        </div>
        <div class="flex min-w-0 flex-wrap items-center gap-x-3 gap-y-1">
          <h1 class="text-xl font-semibold tracking-tight sm:text-2xl">表达式工作台</h1>
          <span
            v-if="status"
            role="status"
            class="inline-flex items-center gap-1.5 rounded-full border border-warning/35 bg-warning/15 px-2.5 py-1 text-xs leading-none"
          >
            <span aria-hidden="true" class="size-1.5 rounded-full bg-warning" />
            {{ status }}
          </span>
        </div>
      </div>

      <div class="flex shrink-0 items-center gap-2.5">
        <Tooltip>
          <TooltipTrigger as-child>
            <Button variant="outline" size="lg" :disabled="store.isBusy" @click="checkScript">
              <Spinner v-if="store.isChecking" />
              <RefreshCwIcon v-else class="size-4" />
              检查脚本
            </Button>
          </TooltipTrigger>
          <TooltipContent>检查当前草稿并列出其中的函数</TooltipContent>
        </Tooltip>

        <Tooltip>
          <TooltipTrigger as-child>
            <Button
              size="lg"
              :variant="canApply ? 'default' : 'secondary'"
              :disabled="store.isBusy || store.hasConflict || !canApply"
              @click="store.applySettings"
            >
              <Spinner v-if="store.isApplying" />
              <SaveIcon v-else-if="store.hasUnsavedChanges" class="size-4" />
              <RefreshCwIcon v-else-if="store.needsApplyRetry" class="size-4" />
              <CheckCircle2Icon v-else class="size-4" />
              {{ applyLabel }}
            </Button>
          </TooltipTrigger>
          <TooltipContent>{{ store.hasConflict ? '加载新配置后可以应用更改' : '保存脚本和全局设置' }}</TooltipContent>
        </Tooltip>
      </div>
    </header>
  </TooltipProvider>
</template>
