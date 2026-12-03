<script setup>
import { computed } from 'vue';
import { scriptLabels, useExpressionStore } from '@/store/useExpressionStore';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { ScrollArea } from '@/components/ui/scroll-area';
import { Badge } from '@/components/ui/badge';
import { BracesIcon } from 'lucide-vue-next';

const props = defineProps({ open: { type: Boolean, default: false } });
const emit = defineEmits(['update:open']);
const store = useExpressionStore();
const isOpen = computed({
  get: () => props.open,
  set: (value) => emit('update:open', value),
});
</script>

<template>
  <Dialog v-model:open="isOpen">
    <DialogContent class="flex h-[76dvh] !w-[calc(100%-2rem)] !max-w-3xl flex-col gap-4 overflow-hidden rounded-xl p-0">
      <DialogHeader class="shrink-0 border-b px-5 py-4 pr-10 text-left">
        <DialogTitle class="flex flex-wrap items-center gap-2.5 text-lg">
          <span aria-hidden="true" class="grid size-9 place-items-center rounded-lg bg-primary/10 text-primary">
            <BracesIcon class="size-5" />
          </span>
          脚本参考
          <Badge variant="secondary" class="font-mono">{{ scriptLabels[store.activeLanguage] }}</Badge>
        </DialogTitle>
        <DialogDescription v-if="store.activeLanguage === 'lua'" class="leading-relaxed">
          Lua 脚本需要返回函数表。先在「脚本测试」里运行 <code class="font-mono text-foreground">double(21)</code>，
          再应用更改，即可在搜索框调用这个函数。
        </DialogDescription>
        <DialogDescription v-else class="leading-relaxed">
          在 <code class="rounded bg-muted px-1.5 py-0.5 font-mono text-foreground">window.expression</code> 中定义函数。
          JavaScript 将在后续版本停用，MCP 脚本管理仅支持 Lua。
        </DialogDescription>
      </DialogHeader>
      <ScrollArea class="mx-5 mb-5 min-h-0 flex-1 overflow-hidden rounded-lg border bg-muted/40">
        <pre class="overflow-x-auto p-4 text-sm leading-6 text-foreground/90"><code>{{ store.references[store.activeLanguage] }}</code></pre>
      </ScrollArea>
    </DialogContent>
  </Dialog>
</template>
