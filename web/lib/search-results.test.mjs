import { strict as assert } from "node:assert";
import { test } from "node:test";
import {
    formatDepartureTime,
    getJourneyStops,
    journeysToRouteCards,
    nextEmptyBoundary,
    parseSearchParams,
    paginationRequest,
    selectPaginationJourneys,
} from "./search-results.ts";

const stop = (id, name, sequence, arrivalTime, departureTime = arrivalTime) => ({
    stop: {
        id,
        name,
        municipality: "Test",
        municipality_part: null,
        locality_detail: null,
        has_platform: false,
        wheelchair_accessible: false,
        has_shelter: false,
        has_info_board: false,
        has_lighting: false,
        latitude: 50 + sequence / 100,
        longitude: 14 + sequence / 100,
    },
    stop_sequence: sequence,
    stop_kind: "scheduled",
    platform_code: null,
    arrival_time: arrivalTime,
    departure_time: departureTime,
});

const journeyResponse = {
    from_stop: { id: "from", name: "Výchozí" },
    to_stop: { id: "to", name: "Cílová" },
    journeys: [{
        departure_time: "2026-12-01T23:55:00",
        arrival_time: "2026-12-02T00:25:00",
        duration: "00:30:00",
        legs: [{
            route_number: "R 42",
            license_number: "license",
            public_number: "42",
            route_name: "Cílová",
            vehicle_mode: "bus",
            departure_time: "2026-12-01T23:55:00",
            arrival_time: "2026-12-02T00:25:00",
            duration: "00:30:00",
            stops: [
                stop("before", "Před výchozí", 1, "2026-12-01T23:40:00"),
                stop("from", "Výchozí", 2, "2026-12-01T23:54:00", "2026-12-01T23:55:00"),
                stop("middle", "Mezilehlá", 3, "2026-12-02T00:10:00"),
                stop("to", "Cílová", 4, "2026-12-02T00:25:00"),
                stop("after", "Za cílovou", 5, "2026-12-02T00:40:00"),
            ],
        }],
    }],
};

test("pagination uses exclusive boundaries and crosses midnight without timezone shifts", () => {
    assert.equal(paginationRequest("2026-12-02T00:00:00", "earlier"), "2026-12-01T00:00:00");
    assert.equal(paginationRequest("2026-12-01T23:59:59", "later"), "2026-12-01T23:59:59.001");
    assert.equal(paginationRequest("2026-12-01T12:00:00", "earlier"), "2026-12-01T00:00:00");
    const journeys = ["2026-12-01T11:00:00", "2026-12-01T12:00:00", "2026-12-01T13:00:00"].map(departure_time => ({ departure_time }));
    assert.deepEqual(selectPaginationJourneys(journeys, "2026-12-01T12:00:00", "earlier"), journeys.slice(0, 1));
    assert.deepEqual(selectPaginationJourneys(journeys, "2026-12-01T12:00:00", "later"), journeys.slice(2));
});

test("empty windows advance by calendar day and preserve exclusive boundaries", () => {
    const later = nextEmptyBoundary("2026-12-31T23:59:59.001", "later");
    assert.equal(paginationRequest(later, "later"), "2027-01-01T00:00:00");
    const earlier = nextEmptyBoundary("2026-01-01T00:00:00", "earlier");
    assert.equal(paginationRequest(earlier, "earlier"), "2025-12-31T00:00:00");
    assert.deepEqual(selectPaginationJourneys([], earlier, "earlier"), []);
    assert.deepEqual(selectPaginationJourneys([{ departure_time: earlier }, { departure_time: earlier }], earlier, "later"), []);
});

test("validates search URL parameters and preserves local date and time", () => {
    assert.deepEqual(
        parseSearchParams(new URLSearchParams("from=from&to=to&date=2026-12-01&time=09%3A30")),
        { ok: true, fromStopId: "from", toStopId: "to", departureTime: "2026-12-01T09:30:00" },
    );
    assert.equal(parseSearchParams(new URLSearchParams("from=from&to=to&date=2026-02-30&time=09%3A30")).ok, false);
    assert.equal(parseSearchParams(new URLSearchParams("from=from&from=other&to=to&date=2026-12-01&time=09%3A30")).ok, false);
    assert.equal(parseSearchParams(new URLSearchParams("from=from&to=to&date=2026-12-01&time=09%3A30&timeType=arrival")).ok, false);
});

test("maps actual journey data to a route card without invented service status", () => {
    const [card] = journeysToRouteCards(journeyResponse, new Date(2026, 11, 1, 23, 40));
    assert.equal(card.title, "za 15 minut");
    assert.equal(card.duration, "30 min");
    assert.equal(card.status, undefined);
    assert.equal(card.segments[0].label, "42");
    assert.equal(card.segments[0].vehicleMode, "bus");
    assert.equal(card.segments[0].departure, "Výchozí");
    assert.equal(card.segments[0].arrival, "Cílová");
    assert.equal(card.segments[0].departureTime, "23:55");
    assert.equal(card.segments[0].arrivalTime, "00:25");
});

test("uses the last stop as direction without changing the requested arrival stop", () => {
    const response = structuredClone(journeyResponse);
    response.journeys[0].legs[0].stops.reverse();

    const [card] = journeysToRouteCards(response, new Date(2026, 11, 1, 23, 40));
    assert.equal(card.segments[0].direction, "Za cílovou");
    assert.equal(card.segments[0].arrival, "Cílová");
});

test("uses a neutral direction when the leg has no stops", () => {
    const response = structuredClone(journeyResponse);
    response.journeys[0].legs[0].stops = [];

    const [card] = journeysToRouteCards(response, new Date(2026, 11, 1, 23, 40));
    assert.equal(card.segments[0].direction, "—");
});

test("selects the requested section from the complete stop list across midnight", () => {
    const selectedStops = getJourneyStops(journeyResponse.journeys[0], "from", "to");
    assert.deepEqual(selectedStops.map(({ stop: { id } }) => id), ["from", "middle", "to"]);
    assert.equal(selectedStops[2].arrival_time, "2026-12-02T00:25:00");
});

test("formats departures within the current day as minutes or hours", () => {
    const now = new Date(2026, 11, 1, 15, 46);
    assert.equal(formatDepartureTime(new Date(2026, 11, 1, 16, 6).toISOString(), now), "za 20 minut");
    assert.equal(formatDepartureTime(new Date(2026, 11, 1, 15, 47).toISOString(), now), "za 1 min 0 s");
    assert.equal(formatDepartureTime(new Date(2026, 11, 1, 15, 49).toISOString(), now), "za 3 min 0 s");
    assert.equal(formatDepartureTime(new Date(2026, 11, 1, 15, 51).toISOString(), now), "za 5 min 0 s");
    assert.equal(formatDepartureTime(new Date(2026, 11, 1, 18, 16).toISOString(), now), "za 2 h 30 min");
    assert.equal(formatDepartureTime(new Date(2026, 11, 1, 16, 46).toISOString(), now), "za 1 h");
});

test("formats imminent and recently departed journeys with seconds or minutes", () => {
    const now = new Date(2026, 11, 1, 15, 46, 30);
    assert.equal(formatDepartureTime(new Date(2026, 11, 1, 15, 46, 0).toISOString(), now), "nyní");
    assert.equal(formatDepartureTime(new Date(2026, 11, 1, 15, 47, 0).toISOString(), now), "za 30 s");
    assert.equal(formatDepartureTime(new Date(2026, 11, 1, 15, 50, 0).toISOString(), now), "za 3 min 30 s");
    assert.equal(formatDepartureTime(new Date(2026, 11, 1, 15, 47, 30).toISOString(), new Date(2026, 11, 1, 15, 48, 30)), "před 1 minutou");
    assert.equal(formatDepartureTime(new Date(2026, 11, 1, 15, 39, 0).toISOString(), now), "před 7 minutami");
});

test("uses the next calendar date at midnight and for tomorrow", () => {
    const now = new Date(2026, 11, 1, 23, 50);
    assert.equal(formatDepartureTime(new Date(2026, 11, 2, 0, 10).toISOString(), now), "zítra v 00:10");
    assert.equal(formatDepartureTime(new Date(2026, 11, 2, 20, 0).toISOString(), now), "zítra v 20:00");
});

test("formats departures on later dates with their local date and time", () => {
    const now = new Date(2026, 11, 1, 15, 46);
    const nextDate = new Date(2026, 11, 3, 20, 0);
    assert.equal(formatDepartureTime(nextDate.toISOString(), now), `${nextDate.toLocaleDateString("cs-CZ", {day: "numeric", month: "numeric"})} v 20:00`);
});

test("does not present past departures as upcoming", () => {
    const now = new Date(2026, 11, 1, 15, 46);
    assert.equal(formatDepartureTime(new Date(2026, 11, 1, 15, 0).toISOString(), now), "dnes v 15:00");
    const yesterday = new Date(2026, 10, 30, 20, 0);
    assert.equal(formatDepartureTime(yesterday.toISOString(), now), `${yesterday.toLocaleDateString("cs-CZ", {day: "numeric", month: "numeric"})} v 20:00`);
});

test("returns a placeholder for an invalid departure date", () => {
    assert.equal(formatDepartureTime("not-a-date", new Date(2026, 11, 1, 15, 46)), "—");
});