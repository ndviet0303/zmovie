<script setup lang="ts">
import { AlertTriangle } from "@lucide/vue";
import { useDemoWatchGate } from "~/composables/useDemoWatchGate";

const { messages } = useLocale();
const isOpen = useDemoWatchGate();
const route = useRoute();
onMounted(() => {
  if (route.query.demo === "blocked") isOpen.value = true;
});
</script>

<template>
  <Teleport to="body">
    <div
      v-if="isOpen"
      class="fixed inset-0 z-[110] flex items-center justify-center bg-black/80 p-4 backdrop-blur-md"
      role="dialog"
      aria-modal="true"
      aria-labelledby="demo-watch-title"
      @click.self="isOpen = false"
      @keydown.esc="isOpen = false"
    >
      <div
        class="w-full max-w-md rounded-3xl border border-white/15 bg-[#1a1413] p-6 text-center shadow-2xl sm:p-8"
      >
        <AlertTriangle class="mx-auto size-10 text-amber-400" />
        <h2
          id="demo-watch-title"
          class="mt-4 font-display text-xl font-bold text-white"
        >
          {{ messages.watch.demoOnlyTitle }}
        </h2>
        <p class="mt-3 text-sm leading-relaxed text-white/70">
          {{ messages.watch.demoOnlyBody }}
        </p>
        <button
          type="button"
          class="mt-6 inline-flex h-12 w-full items-center justify-center rounded-2xl bg-primary px-6 text-sm font-semibold text-primary-container-foreground transition hover:opacity-95"
          @click="isOpen = false"
        >
          {{ messages.watch.demoOnlyAction }}
        </button>
      </div>
    </div>
  </Teleport>
</template>
