import type { Messages } from "../i18n/types";

export function resolveErrorMessage(
  error: unknown,
  messages: Messages,
  fallback?: string,
): string {
  if (!error) return fallback ?? messages.errors.unknown;

  const candidate = error as {
    status?: number;
    statusCode?: number;
    response?: { status?: number };
    name?: string;
    data?: {
      status?: number;
      title?: string;
      code?: string;
      errors?: Array<{ description?: string; code?: string }>;
    };
  };

  const status =
    candidate.status ??
    candidate.statusCode ??
    candidate.response?.status ??
    candidate.data?.status;

  if (status === 401) return messages.errors.unauthorized;
  if (status === 403) return messages.errors.forbidden;
  if (status === 404) return messages.errors.notFound;
  if (status && status >= 500) return messages.errors.serverError;

  if (candidate.name === "AbortError" || candidate.name === "TimeoutError") {
    return messages.errors.timeout;
  }

  if (candidate.name === "FetchError" || candidate.name === "TypeError") {
    return messages.errors.networkError;
  }

  const customDesc = candidate.data?.errors?.[0]?.description;
  if (customDesc && customDesc.trim()) return customDesc;

  const customTitle = candidate.data?.title;
  if (customTitle && customTitle.trim()) return customTitle;

  return fallback ?? messages.errors.unknown;
}
