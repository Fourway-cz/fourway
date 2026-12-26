export interface StopResponse {
    id: string;
    name: string;
    municipality: string;
    municipality_part: string | null;
    locality_detail: string | null;
    has_platform: boolean;
    wheelchair_accessible: boolean;
    has_shelter: boolean;
    has_info_board: boolean;
    has_lighting: boolean;
    latitude: number | null;
    longitude: number | null;
}

export interface JourneyLegStopResponse {
    stop: StopResponse;
    stop_sequence: number;
    stop_kind: string;
    platform_code: string | null;
    arrival_time: string | null;
    departure_time: string | null;
}

export interface JourneyLegResponse {
    route_number: string;
    license_number: string;
    public_number: string | null;
    route_name: string;
    vehicle_mode: VehicleMode;
    departure_time: string;
    arrival_time: string;
    duration: string;
    stops: JourneyLegStopResponse[];
}

export type VehicleMode = "bus" | "trolleybus" | "tram" | "train" | "metro" | "cableCar" | "ferry";

export interface JourneyResponse {
    departure_time: string;
    arrival_time: string;
    duration: string;
    legs: JourneyLegResponse[];
}

export interface JourneysResponse {
    from_stop: StopResponse;
    to_stop: StopResponse;
    journeys: JourneyResponse[];
}

async function readJson<T>(response: Response): Promise<T> {
    if (!response.ok) {
        const detail = await response.text();
        throw Object.assign(new Error(detail || `Požadavek selhal (${response.status}).`), { status: response.status });
    }

    return response.json() as Promise<T>;
}

async function getAntiforgeryToken(signal?: AbortSignal): Promise<string> {
    const response = await fetch("/api/v1/auth/antiforgery", {
        credentials: "same-origin",
        cache: "no-store",
        signal,
    });
    const result = await readJson<{ request_token: string }>(response);
    return result.request_token;
}

export async function apiRequest(path: string, init: RequestInit = {}): Promise<Response> {
    if (!path.startsWith("/api/")) {
        throw new Error("API požadavky musí používat relativní cestu /api/.");
    }

    const method = (init.method ?? "GET").toUpperCase();
    const headers = new Headers(init.headers);

    if (!["GET", "HEAD", "OPTIONS"].includes(method)) {
        headers.set("X-CSRF-TOKEN", await getAntiforgeryToken(init.signal ?? undefined));
    }

    return fetch(path, {
        ...init,
        method,
        headers,
        credentials: "same-origin",
    });
}

export async function searchStops(search: string, signal?: AbortSignal): Promise<StopResponse[]> {
    const params = new URLSearchParams({ Limit: "50" });
    if (search.trim()) params.set("Search", search.trim());

    const response = await apiRequest(`/api/v1/stops?${params}`, { signal });
    return readJson<StopResponse[]>(response);
}

export async function searchJourneys(
    fromStopId: string,
    toStopId: string,
    departureTime: string,
    signal?: AbortSignal,
): Promise<JourneysResponse> {
    const params = new URLSearchParams({
        FromStopId: fromStopId,
        ToStopId: toStopId,
        DepartureTime: departureTime,
        Limit: "100",
    });

    const response = await apiRequest(`/api/v1/journeys?${params}`, { signal });
    return readJson<JourneysResponse>(response);
}
