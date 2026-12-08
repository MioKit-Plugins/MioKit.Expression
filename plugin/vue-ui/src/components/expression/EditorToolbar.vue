<script setup>
import { computed } from 'vue';
import { useExpressionStore } from '@/store/useExpressionStore';
import { useDelayedProgress } from '@/composables/useDelayedProgress';
import McpGuideDialog from '@/components/expression/McpGuideDialog.vue';
import { Button } from '@/components/ui/button';
import { Tooltip, TooltipContent, TooltipProvider, TooltipTrigger } from '@/components/ui/tooltip';
import { LoaderCircleIcon, RefreshCwIcon, SaveIcon } from 'lucide-vue-next';

const emit = defineEmits(['check-script']);
const store = useExpressionStore();
const canApply = computed(() => store.hasUnsavedChanges || store.needsApplyRetry);
const checkProgress = useDelayedProgress(() => store.isChecking);
const applyProgress = useDelayedProgress(() => store.isApplying);
const status = computed(() => {
  if (applyProgress.value) return '正在应用更改…';
  if (checkProgress.value) return '正在检查脚本…';
  if (store.hasConflict) return '有配置更新';
  if (store.hasUnsavedChanges) return '有未保存更改';
  if (store.needsApplyRetry) return '已保存，脚本加载失败';
  return '已保存';
});
const retryingScript = computed(() => store.needsApplyRetry && !store.hasUnsavedChanges);

function checkScript() {
  if (store.isBusy) return;
  emit('check-script');
  return store.checkScript();
}
</script>

<template>
  <TooltipProvider>
    <header aria-label="工作台操作" class="flex shrink-0 flex-wrap items-center gap-2">
      <Tooltip>
        <TooltipTrigger as-child>
          <Button variant="ghost" size="sm" class="px-2 aria-disabled:opacity-60"
            :aria-disabled="store.isBusy" :aria-busy="store.isChecking" @click="checkScript">
            <span aria-hidden="true" class="grid size-4 shrink-0 place-items-center">
              <RefreshCwIcon class="size-4" :class="{ 'motion-safe:animate-spin': checkProgress }" />
            </span>
            检查脚本
          </Button>
        </TooltipTrigger>
        <TooltipContent>检查当前草稿并列出其中的函数</TooltipContent>
      </Tooltip>
      <McpGuideDialog>
        <template #trigger>
          <Button variant="ghost" size="sm" class="px-2 text-muted-foreground">
            AI 接入指南
          </Button>
        </template>
      </McpGuideDialog>
      <div class="ml-auto flex min-w-0 items-center gap-3">
        <p role="status" class="truncate text-xs text-muted-foreground"
          :class="{ 'text-destructive': store.needsApplyRetry }" :title="status">
          {{ status }}
        </p>

        <Tooltip>
          <TooltipTrigger as-child>
            <Button
              size="sm"
              :variant="canApply ? 'default' : 'secondary'"
              class="px-3 aria-disabled:opacity-60"
              :aria-disabled="store.isBusy || store.hasConflict || !canApply"
              :aria-busy="store.isApplying"
              @click="store.applySettings"
            >
              <span aria-hidden="true" class="grid size-4 shrink-0 place-items-center">
                <LoaderCircleIcon v-if="applyProgress" class="size-4 motion-safe:animate-spin" />
                <RefreshCwIcon v-else-if="retryingScript" class="size-4" />
                <SaveIcon v-else class="size-4" />
              </span>
              {{ retryingScript ? '重试加载' : '应用更改' }}
            </Button>
          </TooltipTrigger>
          <TooltipContent>{{ store.hasConflict ? '加载新配置后可以应用更改' : '保存脚本和全局设置' }}</TooltipContent>
        </Tooltip>
      </div>
    </header>
  </TooltipProvider>
</template>
