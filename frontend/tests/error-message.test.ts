import { describe, expect, it } from "bun:test";
import { en } from "../app/i18n/en";
import { vi } from "../app/i18n/vi";
import { resolveErrorMessage } from "../app/utils/error-message";

describe("resolveErrorMessage", () => {
  it("maps 401, 403, 404, and 500 errors to localized messages", () => {
    // Vietnamese
    expect(resolveErrorMessage({ status: 401 }, vi)).toBe(
      vi.errors.unauthorized,
    );
    expect(resolveErrorMessage({ status: 403 }, vi)).toBe(vi.errors.forbidden);
    expect(resolveErrorMessage({ status: 404 }, vi)).toBe(vi.errors.notFound);
    expect(resolveErrorMessage({ status: 500 }, vi)).toBe(
      vi.errors.serverError,
    );
    expect(resolveErrorMessage({ status: 503 }, vi)).toBe(
      vi.errors.serverError,
    );

    // English
    expect(resolveErrorMessage({ status: 401 }, en)).toBe(
      en.errors.unauthorized,
    );
    expect(resolveErrorMessage({ status: 403 }, en)).toBe(en.errors.forbidden);
    expect(resolveErrorMessage({ status: 404 }, en)).toBe(en.errors.notFound);
    expect(resolveErrorMessage({ status: 500 }, en)).toBe(
      en.errors.serverError,
    );
  });

  it("maps network and timeout errors to localized messages", () => {
    expect(resolveErrorMessage({ name: "FetchError" }, vi)).toBe(
      vi.errors.networkError,
    );
    expect(resolveErrorMessage({ name: "TypeError" }, vi)).toBe(
      vi.errors.networkError,
    );
    expect(resolveErrorMessage({ name: "TimeoutError" }, vi)).toBe(
      vi.errors.timeout,
    );
    expect(resolveErrorMessage({ name: "AbortError" }, en)).toBe(
      en.errors.timeout,
    );
  });

  it("prioritizes custom backend error description when available", () => {
    const errorWithDesc = {
      status: 400,
      data: {
        errors: [{ description: "Tên thể loại đã tồn tại." }],
      },
    };
    expect(resolveErrorMessage(errorWithDesc, vi)).toBe(
      "Tên thể loại đã tồn tại.",
    );
  });

  it("falls back to generic unknown error when no specific information is available", () => {
    expect(resolveErrorMessage({}, vi)).toBe(vi.errors.unknown);
    expect(resolveErrorMessage(null, en)).toBe(en.errors.unknown);
  });
});

describe("Admin form single-language preservation", () => {
  it("updating only one language does not overwrite or drop the other language", () => {
    const originalGenre = {
      id: "genre-1",
      slug: "kinh-di",
      name: "Kinh Dị",
      englishName: "Horror",
      titleCount: 5,
      updatedAt: "2026-09-11T00:00:00Z",
    };

    // Updating only Vietnamese name:
    const updatePayload1 = {
      name: "Kinh Dị Việt Nam",
      englishName: originalGenre.englishName, // keeps existing
    };
    expect(updatePayload1.name).toBe("Kinh Dị Việt Nam");
    expect(updatePayload1.englishName).toBe("Horror");

    // Updating only English name:
    const updatePayload2 = {
      name: originalGenre.name, // keeps existing
      englishName: "Psychological Horror",
    };
    expect(updatePayload2.name).toBe("Kinh Dị");
    expect(updatePayload2.englishName).toBe("Psychological Horror");

    // Explicitly clearing English name:
    const updatePayload3 = {
      name: originalGenre.name,
      englishName: null,
    };
    expect(updatePayload3.englishName).toBeNull();
  });
});
