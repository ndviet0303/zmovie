import { computed } from "vue";
import type { Messages, SupportedLocale } from "../i18n/types";
import { vi } from "../i18n/vi";
import { en } from "../i18n/en";

const dictionaries: Record<SupportedLocale, Messages> = { vi, en };

export function normalizeLocale(raw: unknown): SupportedLocale {
  if (typeof raw === "string") {
    const trimmed = raw.trim().toLowerCase();
    if (
      trimmed === "en" ||
      trimmed.startsWith("en-") ||
      trimmed.startsWith("en_")
    ) {
      return "en";
    }
    if (
      trimmed === "vi" ||
      trimmed.startsWith("vi-") ||
      trimmed.startsWith("vi_")
    ) {
      return "vi";
    }
  }
  return "vi";
}

export function useLocale() {
  const cookie = useCookie<string>("zmovie-locale", {
    default: () => "vi",
  });

  const locale = computed<SupportedLocale>({
    get: () => normalizeLocale(cookie.value),
    set: (next: SupportedLocale) => {
      cookie.value = normalizeLocale(next);
    },
  });

  const messages = computed<Messages>(() => dictionaries[locale.value] ?? vi);
  const isVietnamese = computed(() => locale.value === "vi");

  function setLocale(nextLocale: SupportedLocale) {
    cookie.value = normalizeLocale(nextLocale);
  }

  return {
    locale,
    messages,
    isVietnamese,
    setLocale,
  };
}
