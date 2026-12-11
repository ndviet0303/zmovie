<script setup lang="ts">
import { computed } from "vue";
import { useLocale } from "~/composables/useLocale";

const { locale } = useLocale();

useHead({
  htmlAttrs: {
    lang: computed(() => locale.value),
  },
});
</script>

<template>
  <DemoNoticeModal />
  <DemoWatchBlockedModal />
  <NuxtRouteAnnouncer />
  <NuxtLayout>
    <NuxtPage />
  </NuxtLayout>
  <FloatingAssistantWidget />
</template>
