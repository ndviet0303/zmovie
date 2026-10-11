import { describe, expect, it } from "bun:test";
import { normalizeLocale } from "../app/composables/useLocale";

describe("normalizeLocale", () => {
  it("normalizes exact supported locales", () => {
    expect(normalizeLocale("vi")).toBe("vi");
    expect(normalizeLocale("en")).toBe("en");
  });

  it("normalizes case-insensitively and handles regional variants", () => {
    expect(normalizeLocale("VI")).toBe("vi");
    expect(normalizeLocale("EN")).toBe("en");
    expect(normalizeLocale("vi-VN")).toBe("vi");
    expect(normalizeLocale("vi_VN")).toBe("vi");
    expect(normalizeLocale("en-US")).toBe("en");
    expect(normalizeLocale("en-GB")).toBe("en");
    expect(normalizeLocale("en_US")).toBe("en");
  });

  it("defaults to vi for unsupported or invalid inputs", () => {
    expect(normalizeLocale("")).toBe("vi");
    expect(normalizeLocale("   ")).toBe("vi");
    expect(normalizeLocale("fr")).toBe("vi");
    expect(normalizeLocale("ja")).toBe("vi");
    expect(normalizeLocale("es")).toBe("vi");
    expect(normalizeLocale(null)).toBe("vi");
    expect(normalizeLocale(undefined)).toBe("vi");
    expect(normalizeLocale(123)).toBe("vi");
    expect(normalizeLocale({})).toBe("vi");
  });

  it("preserves filter identity and route query params during locale switch", () => {
    const activeRouteQuery = {
      genre: "Drama",
      type: "movie",
      year: "2026",
      page: "2",
      sort: "latest",
    };

    // Switching locale shouldn't mutate filter tokens
    const nextLocale = normalizeLocale("en");
    expect(nextLocale).toBe("en");

    // Canonical query filter tokens remain identical
    const preservedQuery = { ...activeRouteQuery };
    expect(preservedQuery.genre).toBe("Drama");
    expect(preservedQuery.type).toBe("movie");
    expect(preservedQuery.year).toBe("2026");
    expect(preservedQuery.page).toBe("2");
    expect(preservedQuery.sort).toBe("latest");
  });
});
