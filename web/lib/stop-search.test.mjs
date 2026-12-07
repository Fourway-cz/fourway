import { strict as assert } from "node:assert";
import { test } from "node:test";
import { matchesStop, scheduleStopSearch, searchStopsCached } from "./stop-search.ts";

test("matches partial names without regard to case or accents", () => {
    assert.equal(matchesStop("České Budějovice, nádraží", "ceske bud"), true);
    assert.equal(matchesStop("České Budějovice, nádraží", "NADRA"), true);
    assert.equal(matchesStop("České Budějovice, nádraží", "brno"), false);
});

test("matches words across punctuation and ignores extra whitespace", () => {
    assert.equal(matchesStop("Praha, Hlavní nádraží", "  praha   hlavni "), true);
    assert.equal(matchesStop("Praha, Hlavní nádraží", "   "), true);
});

test("shares and caches identical stop searches", async () => {
    const stops = [{ id: "1", name: "Praha" }];
    let calls = 0;
    const request = async () => {
        calls += 1;
        return stops;
    };

    const first = searchStopsCached("  Praha  ", request);
    const second = searchStopsCached("praha", request);

    assert.equal(first, second);
    assert.deepEqual(await Promise.all([first, second]), [stops, stops]);
    assert.equal(await searchStopsCached("Praha", request), stops);
    assert.equal(calls, 1);
});

test("retries a stop search after a failed request", async () => {
    let calls = 0;
    const request = async () => {
        calls += 1;
        if (calls === 1) throw new Error("Temporary failure");
        return [{ id: "2", name: "Brno" }];
    };

    await assert.rejects(searchStopsCached("brno retry", request), /Temporary failure/);
    assert.deepEqual(await searchStopsCached("brno retry", request), [{ id: "2", name: "Brno" }]);
    assert.equal(calls, 2);
});

test("delays an automatic stop search until typing pauses", async () => {
    let calls = 0;
    const settled = new Promise((resolve) => {
        scheduleStopSearch("Praha", async () => {
            calls += 1;
            return [];
        }, {
            onStart: () => {},
            onSuccess: () => {},
            onError: (error) => { throw error; },
            onSettled: resolve,
        }, 20);
    });

    assert.equal(calls, 0);
    await new Promise((resolve) => setTimeout(resolve, 5));
    assert.equal(calls, 0);
    await settled;
    assert.equal(calls, 1);
});

test("uses a 200-millisecond typing pause by default", (t) => {
    let delay;
    t.mock.method(globalThis, "setTimeout", (_callback, milliseconds) => {
        delay = milliseconds;
        return 0;
    });
    const cancel = scheduleStopSearch("Rych", async () => [], {
        onStart: () => {},
        onSuccess: () => {},
        onError: () => {},
        onSettled: () => {},
    });
    assert.equal(delay, 200);
    cancel();
});

test("cancels a pending stop search and ignores a stale in-flight response", async () => {
    let calls = 0;
    let finishRequest;
    let errors = 0;
    let settled = 0;
    let results = 0;
    const cancelPending = scheduleStopSearch("old query", async () => {
        calls += 1;
        return [];
    }, {
        onStart: () => {},
        onSuccess: () => { results += 1; },
        onError: () => { errors += 1; },
        onSettled: () => { settled += 1; },
    }, 20);
    cancelPending();

    let cancelInFlight;
    const started = new Promise((resolve) => {
        cancelInFlight = scheduleStopSearch("stale query", () => {
            calls += 1;
            return new Promise((resolveRequest) => { finishRequest = resolveRequest; });
        }, {
            onStart: resolve,
            onSuccess: () => { results += 1; },
            onError: () => { errors += 1; },
            onSettled: () => { settled += 1; },
        }, 0);
    });
    await started;
    cancelInFlight();

    assert.equal(calls, 1);
    finishRequest([]);
    await new Promise((resolve) => setTimeout(resolve, 0));
    assert.equal(results, 0);
    assert.equal(errors, 0);
    assert.equal(settled, 0);
});