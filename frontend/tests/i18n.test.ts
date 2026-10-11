import { describe, expect, it } from "bun:test";
import { en } from "../app/i18n/en";
import type { Messages } from "../app/i18n/types";
import { vi } from "../app/i18n/vi";

function collectPathsAndValues(
  obj: Record<string, unknown>,
  prefix = "",
): Map<string, unknown> {
  const map = new Map<string, unknown>();
  for (const [key, value] of Object.entries(obj)) {
    const path = prefix ? `${prefix}.${key}` : key;
    if (value !== null && typeof value === "object" && !Array.isArray(value)) {
      const nested = collectPathsAndValues(
        value as Record<string, unknown>,
        path,
      );
      for (const [nKey, nVal] of nested.entries()) {
        map.set(nKey, nVal);
      }
    } else {
      map.set(path, value);
    }
  }
  return map;
}

function extractPlaceholders(str: string): string[] {
  const matches = str.match(/{([a-zA-Z0-9_]+)}/g) || [];
  return matches.map((m) => m.slice(1, -1)).sort();
}

describe("i18n contract integrity", () => {
  it("vi and en dictionaries satisfy Messages contract", () => {
    const viMessages: Messages = vi;
    const enMessages: Messages = en;
    expect(viMessages).toBeDefined();
    expect(enMessages).toBeDefined();
  });

  it("recursively verifies key parity across all paths in vi and en", () => {
    const viMap = collectPathsAndValues(vi as Record<string, unknown>);
    const enMap = collectPathsAndValues(en as Record<string, unknown>);

    const viPaths = Array.from(viMap.keys()).sort();
    const enPaths = Array.from(enMap.keys()).sort();

    const missingInEn = viPaths.filter((p) => !enMap.has(p));
    const missingInVi = enPaths.filter((p) => !viMap.has(p));

    expect(missingInEn).toEqual([]);
    expect(missingInVi).toEqual([]);
    expect(viPaths).toEqual(enPaths);
  });

  it("recursively verifies all values are non-empty and non-whitespace", () => {
    const viMap = collectPathsAndValues(vi as Record<string, unknown>);
    const enMap = collectPathsAndValues(en as Record<string, unknown>);

    for (const [path, val] of viMap.entries()) {
      if (typeof val === "string") {
        expect(val.trim().length).toBeGreaterThan(0);
      } else if (Array.isArray(val)) {
        expect(val.length).toBeGreaterThan(0);
        for (const item of val) {
          expect(typeof item).toBe("string");
          expect((item as string).trim().length).toBeGreaterThan(0);
        }
      } else {
        throw new Error(
          `Unexpected value type at ${path} in vi: ${typeof val}`,
        );
      }
    }

    for (const [path, val] of enMap.entries()) {
      if (typeof val === "string") {
        expect(val.trim().length).toBeGreaterThan(0);
      } else if (Array.isArray(val)) {
        expect(val.length).toBeGreaterThan(0);
        for (const item of val) {
          expect(typeof item).toBe("string");
          expect((item as string).trim().length).toBeGreaterThan(0);
        }
      } else {
        throw new Error(
          `Unexpected value type at ${path} in en: ${typeof val}`,
        );
      }
    }
  });

  it("verifies matching interpolation placeholders across all matching leaf paths", () => {
    const viMap = collectPathsAndValues(vi as Record<string, unknown>);
    const enMap = collectPathsAndValues(en as Record<string, unknown>);

    for (const [path, viVal] of viMap.entries()) {
      const enVal = enMap.get(path);
      if (typeof viVal === "string" && typeof enVal === "string") {
        const viPlaceholders = extractPlaceholders(viVal);
        const enPlaceholders = extractPlaceholders(enVal);
        expect(viPlaceholders).toEqual(enPlaceholders);
      }
    }
  });
});
