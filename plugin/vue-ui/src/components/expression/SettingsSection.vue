<script setup>
import { computed } from 'vue';
import { useExpressionStore } from '@/store/useExpressionStore';
import { Label } from '@/components/ui/label';
import { Switch } from '@/components/ui/switch';
import { NumberField, NumberFieldContent, NumberFieldDecrement, NumberFieldIncrement, NumberFieldInput } from '@/components/ui/number-field';
import { TriangleAlertIcon } from 'lucide-vue-next';

const props = defineProps({ service: { type: Object, required: true } });
const store = useExpressionStore();
const globalCalculateEnabled = computed({
  get: () => !!props.service.Properties.GlobalCalculateEnabled,
  set: (value) => props.service.setProperty('GlobalCalculateEnabled', !!value),
});
const decimalPrecision = computed({
  get: () => store.settings.decimalPrecision,
  set: (value) => {
    const number = Number(value);
    store.settings.decimalPrecision = Number.isFinite(number)
      ? Math.max(0, Math.min(28, Math.round(number)))
      : 0;
  },
});

const settingGroups = [
  {
    key: 'search',
    title: '搜索',
    items: [
      {
        key: 'global',
        title: '全局搜索直接计算',
        description: '输入表达式即可计算。搜索框为空时，可计算剪贴板中的算式。',
      },
    ],
  },
  {
    key: 'scripts',
    title: '脚本',
    items: [
      {
        key: 'scriptEnabled',
        title: '脚本函数',
        description: '控制计算表达式时是否调用脚本函数。',
      },
      {
        key: 'luaScriptEnabled',
        title: 'Lua 脚本',
        description: '启用自定义 Lua 函数。同名自定义函数优先使用 Lua。',
      },
      {
        key: 'javaScriptEnabled',
        title: 'JavaScript 脚本',
        description: '后续版本将停用，请尽快迁移到 Lua。MCP 不提供 JavaScript 源码或配置管理。',
        warning: true,
      },
    ],
  },
  {
    key: 'format',
    title: '结果格式',
    items: [
      {
        key: 'useThousandsSeparator',
        title: '千分位分隔符',
        description: '将 1000000 显示为 1,000,000。',
      },
    ],
  },
];
</script>

<template>
  <div class="min-w-0 space-y-5 p-4">
    <section
      v-for="group in settingGroups"
      :key="group.key"
      :aria-labelledby="`settings-heading-${group.key}`"
      class="space-y-2"
    >
      <h3 :id="`settings-heading-${group.key}`" class="text-sm font-semibold">{{ group.title }}</h3>
      <div class="divide-y rounded-lg border bg-background">
        <div v-for="item in group.items" :key="item.key" class="px-3.5 py-3">
          <div class="flex items-start justify-between gap-3">
            <div class="min-w-0 flex-1">
              <Label :for="`setting-${item.key}`" class="cursor-pointer text-sm font-medium leading-snug">
                {{ item.title }}
              </Label>
              <p v-if="!item.warning" :id="`setting-${item.key}-description`" class="mt-1 text-xs leading-relaxed text-muted-foreground">
                {{ item.description }}
              </p>
            </div>
            <Switch
              v-if="item.key === 'global'"
              :id="`setting-${item.key}`"
              v-model="globalCalculateEnabled"
              :aria-describedby="`setting-${item.key}-description`"
              :disabled="service._loading || !!service._error"
              class="mt-0.5"
            />
            <Switch
              v-else
              :id="`setting-${item.key}`"
              v-model="store.settings[item.key]"
              :aria-describedby="`setting-${item.key}-description`"
              :disabled="store.isApplying"
              class="mt-0.5"
            />
          </div>
          <p
            v-if="item.warning"
            :id="`setting-${item.key}-description`"
            class="mt-2 flex items-start gap-2 rounded-md bg-warning/10 px-2.5 py-2 text-xs leading-relaxed"
          >
            <TriangleAlertIcon aria-hidden="true" class="mt-0.5 size-3.5 shrink-0 text-warning" />
            <span>{{ item.description }}</span>
          </p>
        </div>

        <div v-if="group.key === 'format'" class="px-3.5 py-3">
          <div class="flex flex-wrap items-center justify-between gap-2">
            <Label for="decimal-precision" class="text-sm font-medium">小数精度</Label>
            <NumberField
              id="decimal-precision"
              v-model="decimalPrecision"
              :min="0"
              :max="28"
              :step="1"
              :disabled="store.isApplying"
              class="w-28"
            >
              <NumberFieldContent class="bg-card">
                <NumberFieldDecrement aria-label="减少小数位数" />
                <NumberFieldInput aria-describedby="decimal-precision-description" class="h-9 tabular-nums" />
                <NumberFieldIncrement aria-label="增加小数位数" />
              </NumberFieldContent>
            </NumberField>
          </div>
          <p id="decimal-precision-description" class="mt-1 text-xs leading-relaxed text-muted-foreground">
            小数最多保留 28 位，0 表示舍入到整数。浮点结果按自身精度显示。
          </p>
        </div>
      </div>
    </section>

    <div
      v-if="store.hasUnsavedChanges || store.hasConflict"
      role="status"
      class="flex items-start gap-2 rounded-lg border border-warning/30 bg-warning/10 px-3 py-2.5 text-xs leading-relaxed"
    >
      <TriangleAlertIcon aria-hidden="true" class="mt-0.5 size-3.5 shrink-0 text-warning" />
      <span v-if="store.hasConflict">加载最新配置后可以应用更改。</span>
      <span v-else>有未保存的更改，点击顶部「应用更改」保存。</span>
    </div>
  </div>
</template>
