// Demo site hosts a single film; every other title is blocked at /watch/:slug.
export const DEMO_WATCH_SLUG = "natra-2-ma-dong-nao-hai";

export function useDemoWatchGate() {
  return useState("demo-watch-blocked", () => false);
}
