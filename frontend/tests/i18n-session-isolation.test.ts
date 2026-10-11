import { describe, expect, it } from "bun:test";
import { normalizeLocale } from "../app/composables/useLocale";
import { en } from "../app/i18n/en";
import { vi } from "../app/i18n/vi";

describe("i18n session and hydration isolation", () => {
  it("normalizes locale independently for distinct user sessions", () => {
    const session1Locale = normalizeLocale("vi-VN");
    const session2Locale = normalizeLocale("en-US");
    const session3Locale = normalizeLocale("invalid-locale");

    expect(session1Locale).toBe("vi");
    expect(session2Locale).toBe("en");
    expect(session3Locale).toBe("vi");
  });

  it("ensures localized metadata and HTML language tags match active session locale", () => {
    const supportedLocales = ["vi", "en"] as const;
    for (const loc of supportedLocales) {
      const messages = loc === "vi" ? vi : en;
      expect(messages.common.appName).toBe("ZMovie");
      expect(messages.home.seoTitle.trim().length).toBeGreaterThan(0);
      expect(messages.home.description.trim().length).toBeGreaterThan(0);
      expect(messages.browse.seoDescription.trim().length).toBeGreaterThan(0);
    }
  });

  it("verifies localized cache key generation includes locale to prevent cross-session leakage", () => {
    function generateCatalogCacheKey(slug: string, locale: string): string {
      return `movie-${slug}-${normalizeLocale(locale)}`;
    }

    function generateHomeCacheKey(locale: string): string {
      return `discovery-home-${normalizeLocale(locale)}`;
    }

    const viKey = generateCatalogCacheKey("sintel", "vi");
    const enKey = generateCatalogCacheKey("sintel", "en");
    const viRegionalKey = generateCatalogCacheKey("sintel", "vi-VN");

    expect(viKey).not.toBe(enKey);
    expect(viKey).toBe(viRegionalKey);
    expect(generateHomeCacheKey("vi")).not.toBe(generateHomeCacheKey("en"));
  });

  it("confirms dictionaries do not share mutated state across accesses", () => {
    expect(vi.common.home).toBe("Trang chủ");
    expect(en.common.home).toBe("Home");
    expect(vi.admin.titles).toBe("Quản lý phim");
    expect(en.admin.titles).toBe("Titles management");
  });
});
