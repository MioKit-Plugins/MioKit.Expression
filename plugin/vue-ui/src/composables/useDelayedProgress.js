import { ref, watch } from 'vue';

// Keep this in sync with framework-ui/src/composables/useDelayedProgress.js.
// Delay only the visual indicator. Interaction guards must use the actual pending state.
export function useDelayedProgress(source) {
  const visible = ref(false);
  watch(source, (pending, _, onCleanup) => {
    visible.value = false;
    if (!pending) return;
    const timer = setTimeout(() => { visible.value = true; }, 250);
    onCleanup(() => clearTimeout(timer));
  }, { immediate: true, flush: 'sync' });
  return visible;
}
