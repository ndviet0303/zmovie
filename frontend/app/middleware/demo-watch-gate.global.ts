import {
  DEMO_WATCH_SLUG,
  useDemoWatchGate,
} from "~/composables/useDemoWatchGate";

export default defineNuxtRouteMiddleware((to, from) => {
  if (to.name !== "watch-slug" || to.params.slug === DEMO_WATCH_SLUG) return;
  useDemoWatchGate().value = true;
  // Direct visit has nothing to stay on (and SSR state would be lost), so land
  // on the title page and let the modal read the flag from the query.
  return from.name
    ? abortNavigation()
    : navigateTo({
        path: `/movies/${to.params.slug}`,
        query: { demo: "blocked" },
      });
});
