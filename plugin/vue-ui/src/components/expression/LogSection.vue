<script setup>
import { ref, watch } from 'vue';
import { useExpressionStore } from '@/store/useExpressionStore';
import { Button } from '@/components/ui/button';
import { TerminalIcon, Trash2Icon } from 'lucide-vue-next';

const store = useExpressionStore();
const containerRef = ref(null);
let followTail = true;

const levelMeta = {
  info: { label: 'INFO', dot: 'bg-information' },
  warning: { label: 'WARN', dot: 'bg-warning' },
  error: { label: 'ERROR', dot: 'bg-destructive', text: 'text-destructive' },
  debug: { label: 'DEBUG', dot: 'bg-muted-foreground' },
};

function getLevel(level) {
  return levelMeta[level] || levelMeta.info;
}

function updateFollowTail(event) {
  const viewer = event.currentTarget;
  followTail = viewer.scrollHeight - viewer.scrollTop - viewer.clientHeight <= 24;
}

watch([containerRef, () => store.logs.at(-1)?.id], ([viewer, latestLog]) => {
  if (latestLog == null) followTail = true;
  if (viewer && followTail) viewer.scrollTop = viewer.scrollHeight;
}, { flush: 'post' });
</script>

<template>
  <section aria-labelledby="expression-log-title" class="flex h-full min-h-0 flex-col overflow-hidden bg-background/45">
    <div class="flex h-12 shrink-0 items-center justify-between gap-2 border-b bg-card px-4">
      <div class="flex min-w-0 items-center gap-2">
        <TerminalIcon aria-hidden="true" class="size-4 shrink-0 text-muted-foreground" />
        <h3 id="expression-log-title" class="shrink-0 text-sm font-semibold">运行日志</h3>
        <span v-if="store.logs.length" class="truncate text-xs tabular-nums text-muted-foreground">
          {{ store.logs.length }} 条
        </span>
      </div>
      <Button
        variant="ghost"
        size="sm"
        class="h-8 shrink-0 px-2 text-muted-foreground"
        :disabled="!store.logs.length"
        aria-label="清空日志"
        @click="store.clearLogs"
      >
        <Trash2Icon aria-hidden="true" class="size-4" />
        清空
      </Button>
    </div>

    <div
      ref="containerRef"
      role="log"
      aria-label="运行日志内容"
      :tabindex="store.logs.length ? 0 : undefined"
      class="min-h-0 flex-1 overflow-y-auto focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-ring"
      @scroll.passive="updateFollowTail"
    >
      <ol v-if="store.logs.length" class="divide-y px-4 py-1 font-mono">
        <li
          v-for="log in store.logs"
          :key="log.id"
          class="grid grid-cols-[minmax(4.25rem,max-content)_3.25rem_minmax(0,1fr)] items-start gap-x-2.5 py-2 text-xs leading-relaxed"
        >
          <span class="text-muted-foreground tabular-nums">{{ log.timestamp }}</span>
          <span class="inline-flex items-center gap-1.5 font-medium" :class="getLevel(log.level).text || 'text-muted-foreground'">
            <span class="size-1.5 shrink-0 rounded-full" :class="getLevel(log.level).dot" />
            {{ getLevel(log.level).label }}
          </span>
          <span class="whitespace-pre-wrap [overflow-wrap:anywhere]">{{ log.message }}</span>
        </li>
      </ol>

      <div
        v-else
        class="flex min-h-full flex-col items-center justify-center gap-2 px-4 py-5 text-center"
      >
        <TerminalIcon aria-hidden="true" class="size-5 text-muted-foreground" />
        <p class="text-sm font-medium">暂无运行日志</p>
        <p class="text-xs text-muted-foreground">检查或试算脚本后可在这里查看输出。</p>
      </div>
    </div>
  </section>
</template>
