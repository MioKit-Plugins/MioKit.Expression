<script setup>
import { BracesIcon, CalculatorIcon, PlugIcon } from 'lucide-vue-next';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from '@/components/ui/dialog';

const open = defineModel('open', { type: Boolean, default: false });

const toolGroups = [
  {
    id: 'mcp-calculation-tools',
    title: '计算与函数',
    icon: CalculatorIcon,
    tools: [
      { name: 'calculate', call: 'call_read', description: '使用 NCalc 运算符和内置数学函数计算。' },
      { name: 'calculate_with_scripts', call: 'call_write', description: '使用当前已应用的脚本函数计算。' },
      { name: 'list_functions', call: 'call_read', description: '查看工作台的函数、来源及生效状态。' },
    ],
    example: '「计算 1 + 2 * 3」或「用已应用的脚本计算 double(21)」。',
  },
  {
    id: 'mcp-lua-tools',
    title: 'Lua 配置',
    icon: BracesIcon,
    tools: [
      { name: 'get_lua_config', call: 'call_read', description: '读取已保存的 Lua 源码、启用状态和修订号。' },
      { name: 'check_lua', call: 'call_write', description: '运行初始化代码检查草稿，列出导出的函数。草稿仍待应用。' },
      { name: 'apply_lua_config', call: 'call_write', description: '保存 Lua 源码与启用状态，使配置生效。' },
    ],
    example: '「检查这段 Lua，列出可调用的函数。通过后保存并启用。」',
  },
];
</script>

<template>
  <Dialog v-model:open="open">
    <DialogTrigger v-if="$slots.trigger" as-child>
      <slot name="trigger" />
    </DialogTrigger>
    <DialogContent class="flex max-h-[calc(100dvh-1.5rem)] w-[calc(100%-1.5rem)] !max-w-[760px] flex-col gap-0 overflow-hidden rounded-xl p-0 sm:max-h-[calc(100dvh-3rem)]">
      <DialogHeader class="shrink-0 border-b px-4 py-3 pr-9 text-left sm:px-6 sm:pr-10">
        <DialogTitle class="flex items-center gap-2.5 text-base">
          <span aria-hidden="true" class="flex size-8 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary">
            <PlugIcon class="size-4" />
          </span>
          MCP 使用指南
        </DialogTitle>
        <DialogDescription>通过 MioKit Host MCP 计算表达式和管理工作台的 Lua 配置。</DialogDescription>
      </DialogHeader>

      <div
        role="region"
        aria-label="MCP 指南内容"
        tabindex="0"
        class="min-h-0 space-y-3 overflow-y-auto overscroll-contain px-4 py-3 focus-visible:outline-1 focus-visible:-outline-offset-2 focus-visible:outline-ring sm:px-6"
      >
        <section aria-labelledby="mcp-connect-title" class="rounded-lg border bg-muted/35 px-3.5 py-3">
          <h3 id="mcp-connect-title" class="mb-2 text-sm font-semibold">连接 MioKit</h3>
          <ol class="ml-4 list-decimal space-y-1.5 text-sm leading-5 text-muted-foreground marker:font-medium marker:text-foreground">
            <li>在 MioKit「基础设置 → 其他 → AI 设置」开启 Host MCP。复制页面显示的地址，以 Streamable HTTP 连接。</li>
            <li>
              插件启用后，用 <code class="font-medium text-foreground">browse</code> 找到
              <code class="break-all rounded bg-background px-1 py-0.5 text-foreground">plugin/miokit.expression/expression</code>，
              再用 <code class="font-medium text-foreground">describe</code> 查看工具参数。
            </li>
          </ol>
        </section>

        <div class="grid gap-3 sm:grid-cols-2">
          <section
            v-for="group in toolGroups"
            :key="group.id"
            :aria-labelledby="group.id"
            class="flex min-w-0 flex-col overflow-hidden rounded-lg border bg-card"
          >
            <h3 :id="group.id" class="flex items-center gap-2 border-b px-3.5 py-2 text-sm font-semibold">
              <component :is="group.icon" aria-hidden="true" class="size-4 text-primary" />
              {{ group.title }}
            </h3>
            <dl class="flex-1 divide-y px-3.5">
              <div v-for="tool in group.tools" :key="tool.name" class="space-y-0.5 py-1.5">
                <dt class="flex flex-wrap items-center justify-between gap-x-2 gap-y-1">
                  <code class="break-all text-sm font-medium">{{ tool.name }}</code>
                  <Badge :variant="tool.call === 'call_read' ? 'secondary' : 'outline'" class="font-mono text-[11px] font-normal">
                    {{ tool.call }}
                  </Badge>
                </dt>
                <dd class="text-sm leading-5 text-muted-foreground">{{ tool.description }}</dd>
              </div>
            </dl>
            <p class="border-t bg-muted/30 px-3.5 py-2 text-sm leading-5 text-foreground">
              {{ group.example }}
            </p>
          </section>
        </div>

        <section aria-labelledby="mcp-apply-title" class="space-y-1.5 rounded-lg border bg-muted/35 px-3.5 py-3 text-sm leading-5">
          <h3 id="mcp-apply-title" class="text-sm font-semibold">保存 Lua 配置</h3>
          <p class="text-muted-foreground">
            先用 <code class="text-foreground">get_lua_config</code> 读取 <code class="text-foreground">revision</code>，
            将它作为 <code class="text-foreground">expectedRevision</code> 连同 <code class="text-foreground">source</code> 和
            <code class="text-foreground">enabled</code> 提交给 <code class="text-foreground">apply_lua_config</code>。
            修订号仅在本次插件运行期间有效。遇到冲突时，重新读取配置并核对更改后再提交。
          </p>
          <p class="text-muted-foreground">
            JavaScript 源码和开关只能在工作台编辑。已启用并应用的 JavaScript 函数仍可由
            <code class="text-foreground">calculate_with_scripts</code> 调用。
          </p>
        </section>
      </div>

      <div class="flex shrink-0 justify-end border-t bg-card px-4 py-2 sm:px-6">
        <DialogClose as-child><Button size="sm">关闭指南</Button></DialogClose>
      </div>
    </DialogContent>
  </Dialog>
</template>
