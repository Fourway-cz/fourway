import type { StopResponse } from "./api";

const stopSearchCache = new Map<string, Promise<StopResponse[]>>();

function normalizeSearchText(value: string): string {
    return value
        .normalize("NFD")
        .replace(/\p{Diacritic}/gu, "")
        .toLowerCase()
        .replace(/[^\p{L}\p{N}]+/gu, " ")
        .trim()
        .replace(/\s+/g, " ");
}

export function matchesStop(name: string, query: string): boolean {
    const normalizedName = normalizeSearchText(name);
    const normalizedQuery = normalizeSearchText(query);

    if (!normalizedQuery) return true;

    return normalizedQuery.split(" ").every((word) => normalizedName.includes(word));
}

export function scheduleStopSearch(
    query: string,
    request: (query: string) => Promise<StopResponse[]>,
    callbacks: {
        onStart: () => void;
        onSuccess: (stops: StopResponse[]) => void;
        onError: (error: unknown) => void;
        onSettled: () => void;
    },
    delay = 200,
): () => void {
    let isCurrent = true;
    const timer = setTimeout(() => {
        if (!isCurrent) return;

        callbacks.onStart();
        request(query)
            .then((stops) => {
                if (isCurrent) callbacks.onSuccess(stops);
            })
            .catch((error: unknown) => {
                if (isCurrent) callbacks.onError(error);
            })
            .finally(() => {
                if (isCurrent) callbacks.onSettled();
            });
    }, delay);

    return () => {
        isCurrent = false;
        clearTimeout(timer);
    };
}

export function searchStopsCached(
    query: string,
    request: (search: string) => Promise<StopResponse[]>,
): Promise<StopResponse[]> {
    const trimmedQuery = query.trim();
    const cacheKey = normalizeSearchText(trimmedQuery);
    const cachedRequest = stopSearchCache.get(cacheKey);

    if (cachedRequest) return cachedRequest;

    const requestPromise = Promise.resolve().then(() => request(trimmedQuery));
    const sharedRequest = requestPromise.catch((error: unknown) => {
        if (stopSearchCache.get(cacheKey) === sharedRequest) {
            stopSearchCache.delete(cacheKey);
        }
        throw error;
    });

    stopSearchCache.set(cacheKey, sharedRequest);
    return sharedRequest;
}