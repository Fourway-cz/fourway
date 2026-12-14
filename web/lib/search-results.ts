import type { JourneyLegResponse, JourneyLegStopResponse, JourneyResponse, JourneysResponse } from "@/lib/api";
import type { RouteCardProps } from "@/components/connections/route-card";

export type SearchRouteCard = RouteCardProps & { id: string };

export type PaginationDirection = "earlier" | "later";

function wallClock(value: string): Date {
    return new Date(`${value.replace(/Z$/, "")}Z`);
}

function localIso(value: Date): string {
    return value.toISOString().replace(/\.000Z$/, "").replace(/Z$/, "");
}

export function paginationRequest(boundary: string, direction: PaginationDirection): string {
    const date = wallClock(boundary);
    if (direction === "later") {
        date.setUTCMilliseconds(date.getUTCMilliseconds() + 1);
    } else {
        const midnight = date.getUTCHours() === 0 && date.getUTCMinutes() === 0
            && date.getUTCSeconds() === 0 && date.getUTCMilliseconds() === 0;
        date.setUTCHours(0, 0, 0, 0);
        if (midnight) date.setUTCDate(date.getUTCDate() - 1);
    }
    return localIso(date);
}

export function nextEmptyBoundary(request: string, direction: PaginationDirection): string {
    if (direction === "earlier") return request;
    const date = wallClock(request);
    date.setUTCHours(0, 0, 0, 0);
    date.setUTCDate(date.getUTCDate() + 1);
    date.setUTCMilliseconds(-1);
    return localIso(date);
}

export function selectPaginationJourneys<T extends { departure_time: string }>(
    journeys: T[], boundary: string, direction: PaginationDirection,
): T[] {
    const boundaryTime = wallClock(boundary).getTime();
    return journeys.filter((journey) => {
        const time = wallClock(journey.departure_time).getTime();
        return direction === "earlier" ? time < boundaryTime : time > boundaryTime;
    });
}

export type SearchParamsResult =
    | { ok: true; fromStopId: string; toStopId: string; departureTime: string }
    | { ok: false; error: string };

export function parseSearchParams(params: URLSearchParams): SearchParamsResult {
    const from = params.getAll("from");
    const to = params.getAll("to");
    const date = params.getAll("date");
    const time = params.getAll("time");
    const timeType = params.getAll("timeType");

    if (from.length !== 1 || to.length !== 1 || date.length !== 1 || time.length !== 1
        || timeType.length > 1 || (timeType.length === 1 && timeType[0] !== "departure")) {
        return { ok: false, error: "Zkontrolujte parametry vyhledávání a zadejte čas odjezdu." };
    }

    const fromStopId = from[0].trim();
    const toStopId = to[0].trim();
    const dateMatch = /^(\d{4})-(\d{2})-(\d{2})$/.exec(date[0]);
    const timeMatch = /^(\d{2}):(\d{2})$/.exec(time[0]);
    const parsedDate = new Date(`${date[0]}T00:00:00.000Z`);

    if (!fromStopId || !toStopId || fromStopId === toStopId || !dateMatch || !timeMatch
        || Number.isNaN(parsedDate.getTime()) || parsedDate.toISOString().slice(0, 10) !== date[0]
        || Number(timeMatch[1]) > 23 || Number(timeMatch[2]) > 59) {
        return { ok: false, error: "Zkontrolujte výchozí a cílovou zastávku, datum a čas odjezdu." };
    }

    return {
        ok: true,
        fromStopId,
        toStopId,
        departureTime: `${date[0]}T${time[0]}:00`,
    };
}

export function formatDepartureTime(value: string, now: Date): string {
    const departure = new Date(value);
    if (Number.isNaN(departure.getTime())) return "—";

    const difference = departure.getTime() - now.getTime();
    const departureDay = Date.UTC(departure.getFullYear(), departure.getMonth(), departure.getDate());
    const currentDay = Date.UTC(now.getFullYear(), now.getMonth(), now.getDate());
    const dayDifference = (departureDay - currentDay) / 86_400_000;
    const time = departure.toLocaleTimeString("cs-CZ", {hour: "2-digit", minute: "2-digit"});

    if (departure.getFullYear() === now.getFullYear()
        && departure.getMonth() === now.getMonth()
        && departure.getDate() === now.getDate()
        && departure.getHours() === now.getHours()
        && departure.getMinutes() === now.getMinutes()) {
        return "nyní";
    }

    if (difference > 0 && difference < 60_000) {
        return `za ${Math.ceil(difference / 1_000)} s`;
    }

    if (difference > 0 && difference < 10 * 60_000) {
        const totalSeconds = Math.ceil(difference / 1_000);
        const minutes = Math.floor(totalSeconds / 60);
        const seconds = totalSeconds % 60;
        return `za ${minutes} min ${seconds} s`;
    }

    if (difference < 0 && difference > -10 * 60_000) {
        const minutes = Math.max(1, Math.floor(-difference / 60_000));
        const minuteUnit = minutes === 1 ? "minutou" : "minutami";
        return `před ${minutes} ${minuteUnit}`;
    }

    if (dayDifference === 0) {
        const minutesUntilDeparture = Math.ceil((departure.getTime() - now.getTime()) / 60_000);
        if (minutesUntilDeparture > 0) {
            const hours = Math.floor(minutesUntilDeparture / 60);
            const minutes = minutesUntilDeparture % 60;
            if (hours > 0) {
                return minutes > 0 ? `za ${hours} h ${minutes} min` : `za ${hours} h`;
            }
            const minuteUnit = minutesUntilDeparture === 1
                ? "minutu"
                : minutesUntilDeparture >= 2 && minutesUntilDeparture <= 4
                    ? "minuty"
                    : "minut";
            return `za ${minutesUntilDeparture} ${minuteUnit}`;
        }
        return `dnes v ${time}`;
    }

    if (dayDifference === 1) return `zítra v ${time}`;

    const date = departure.toLocaleDateString("cs-CZ", {
        day: "numeric",
        month: "numeric",
        ...(departure.getFullYear() !== now.getFullYear() ? {year: "numeric"} : {}),
    });
    return `${date} v ${time}`;
}

function matchesTime(value: string | null, targetTime: string): boolean {
    if (!value) return false;
    const valueTime = new Date(value).getTime();
    const target = new Date(targetTime).getTime();
    return Number.isFinite(valueTime) && valueTime === target;
}

function findStopSection(
    leg: JourneyLegResponse,
    fromStopId: string | undefined,
    toStopId: string | undefined,
): JourneyLegStopResponse[] {
    const orderedStops = [...leg.stops].sort((first, second) => first.stop_sequence - second.stop_sequence);
    const startCandidates = orderedStops.flatMap((entry, index) => {
        const matchesId = fromStopId !== undefined && entry.stop.id === fromStopId;
        const matchesSchedule = matchesTime(entry.departure_time ?? entry.arrival_time, leg.departure_time);
        return matchesId || matchesSchedule ? [{ index, matchesId, matchesSchedule }] : [];
    });
    const endCandidates = orderedStops.flatMap((entry, index) => {
        const matchesId = toStopId !== undefined && entry.stop.id === toStopId;
        const matchesSchedule = matchesTime(entry.arrival_time ?? entry.departure_time, leg.arrival_time);
        return matchesId || matchesSchedule ? [{ index, matchesId, matchesSchedule }] : [];
    });

    let bestSection: { start: number; end: number; score: number } | undefined;
    for (const start of startCandidates) {
        for (const end of endCandidates) {
            if (end.index <= start.index) continue;
            const score = Number(start.matchesId) * 2 + Number(start.matchesSchedule)
                + Number(end.matchesId) * 2 + Number(end.matchesSchedule);
            if (!bestSection || score > bestSection.score
                || (score === bestSection.score && end.index - start.index < bestSection.end - bestSection.start)) {
                bestSection = { start: start.index, end: end.index, score };
            }
        }
    }

    return bestSection ? orderedStops.slice(bestSection.start, bestSection.end + 1) : [];
}

export function getJourneyStops(
    journey: JourneyResponse,
    fromStopId: string,
    toStopId: string,
): JourneyLegStopResponse[] {
    const lastLegIndex = journey.legs.length - 1;
    return journey.legs.flatMap((leg, index) => findStopSection(
        leg,
        index === 0 ? fromStopId : undefined,
        index === lastLegIndex ? toStopId : undefined,
    ));
}

function formatClockTime(value: string): string {
    const date = new Date(value);
    return Number.isNaN(date.getTime())
        ? "—"
        : date.toLocaleTimeString("cs-CZ", { hour: "2-digit", minute: "2-digit" });
}

function durationMinutes(value: string): number | undefined {
    const timeSpan = /^(\d+):([0-5]?\d)(?::([0-5]?\d)(?:\.\d+)?)?$/.exec(value);
    if (timeSpan) {
        return Number(timeSpan[1]) * 60 + Number(timeSpan[2]) + (Number(timeSpan[3] ?? 0) >= 30 ? 1 : 0);
    }

    const isoDuration = /^PT(?:(\d+)H)?(?:(\d+)M)?(?:(\d+)S)?$/i.exec(value);
    if (isoDuration) {
        return Number(isoDuration[1] ?? 0) * 60 + Number(isoDuration[2] ?? 0)
            + (Number(isoDuration[3] ?? 0) >= 30 ? 1 : 0);
    }

    return undefined;
}

function formatMinutes(minutes: number): string {
    const hours = Math.floor(minutes / 60);
    const remainder = minutes % 60;
    if (hours > 0) return remainder > 0 ? `${hours} h ${remainder} min` : `${hours} h`;
    return `${minutes} min`;
}

function formatDuration(value: string): string {
    const minutes = durationMinutes(value);
    return minutes === undefined ? value || "—" : formatMinutes(minutes);
}

function transferDuration(previousArrival: string, nextDeparture: string): string {
    const arrival = new Date(previousArrival).getTime();
    const departure = new Date(nextDeparture).getTime();
    if (!Number.isFinite(arrival) || !Number.isFinite(departure) || departure < arrival) return "—";
    return formatMinutes(Math.round((departure - arrival) / 60_000));
}

export function journeysToRouteCards(response: JourneysResponse, now: Date): SearchRouteCard[] {
    return response.journeys.map((journey, journeyIndex) => {
        const lastLegIndex = journey.legs.length - 1;
        const segments: RouteCardProps["segments"] = [];

        journey.legs.forEach((leg, legIndex) => {
            const section = findStopSection(
                leg,
                legIndex === 0 ? response.from_stop.id : undefined,
                legIndex === lastLegIndex ? response.to_stop.id : undefined,
            );
            const departureStop = section[0];
            const arrivalStop = section.at(-1);
            const terminalStop = leg.stops.reduce<JourneyLegStopResponse | undefined>(
                (lastStop, currentStop) => !lastStop || currentStop.stop_sequence > lastStop.stop_sequence
                    ? currentStop
                    : lastStop,
                undefined,
            );

            if (legIndex > 0) {
                segments.push({
                    type: "transfer",
                    id: `transfer-${journeyIndex}-${legIndex}`,
                    duration: transferDuration(journey.legs[legIndex - 1].arrival_time, leg.departure_time),
                });
            }

            segments.push({
                type: "leg",
                id: `leg-${journeyIndex}-${legIndex}`,
                variant: "generic",
                vehicleMode: leg.vehicle_mode,
                label: leg.public_number?.trim() || leg.route_number || "—",
                direction: terminalStop?.stop.name || "—",
                departureTime: formatClockTime(departureStop?.departure_time ?? leg.departure_time),
                arrivalTime: formatClockTime(arrivalStop?.arrival_time ?? leg.arrival_time),
                departure: departureStop?.stop.name ?? (legIndex === 0 ? response.from_stop.name : "—"),
                arrival: arrivalStop?.stop.name ?? (legIndex === lastLegIndex ? response.to_stop.name : "—"),
            });
        });

        const departure = new Date(journey.departure_time);
        const date = Number.isNaN(departure.getTime())
            ? "—"
            : departure.toLocaleDateString("cs-CZ", { day: "numeric", month: "numeric" });

        return {
            id: `journey-${journeyIndex}`,
            title: formatDepartureTime(journey.departure_time, now),
            departureDateTime: journey.departure_time,
            duration: formatDuration(journey.duration),
            date,
            segments,
        };
    });
}