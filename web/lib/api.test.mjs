import { strict as assert } from "node:assert";
import { test } from "node:test";
import { apiRequest } from "./api.ts";

const originalFetch = globalThis.fetch;

test.afterEach(() => {
    globalThis.fetch = originalFetch;
});

test("GET requests use same-origin credentials without fetching a CSRF token", async () => {
    const calls = [];
    globalThis.fetch = async (input, init = {}) => {
        calls.push({ input, init });
        return Response.json([]);
    };

    const response = await apiRequest("/api/v1/stops?Limit=50");

    assert.equal(response.status, 200);
    assert.equal(calls.length, 1);
    assert.equal(calls[0].input, "/api/v1/stops?Limit=50");
    assert.equal(calls[0].init.method, "GET");
    assert.equal(calls[0].init.credentials, "same-origin");
    assert.equal(new Headers(calls[0].init.headers).has("X-CSRF-TOKEN"), false);
    assert.equal(calls[0].init.cache, undefined);
});

test("state-changing requests fetch a CSRF token and merge custom headers", async () => {
    const calls = [];
    globalThis.fetch = async (input, init = {}) => {
        calls.push({ input, init });
        if (String(input).endsWith("/auth/antiforgery")) {
            return Response.json({ request_token: "token-123" });
        }

        return new Response(null, { status: 204 });
    };

    const response = await apiRequest("/api/v1/auth/logout", {
        method: "post",
        headers: { "Content-Type": "application/json", "X-Custom": "value" },
        body: "{}"
    });

    assert.equal(response.status, 204);
    assert.equal(calls.length, 2);
    assert.equal(calls[0].input, "/api/v1/auth/antiforgery");
    assert.equal(calls[0].init.cache, "no-store");
    assert.equal(calls[0].init.credentials, "same-origin");

    const request = calls[1];
    assert.equal(request.input, "/api/v1/auth/logout");
    assert.equal(request.init.method, "POST");
    assert.equal(request.init.credentials, "same-origin");
    assert.equal(request.init.body, "{}");
    const headers = new Headers(request.init.headers);
    assert.equal(headers.get("X-CSRF-TOKEN"), "token-123");
    assert.equal(headers.get("Content-Type"), "application/json");
    assert.equal(headers.get("X-Custom"), "value");
});

test("rejects paths outside the relative /api/ prefix before calling fetch", async () => {
    let called = false;
    globalThis.fetch = async () => {
        called = true;
        return Response.json({});
    };

    await assert.rejects(apiRequest("/v1/stops"), /relativní cestu \/api\//);
    await assert.rejects(apiRequest("https://evil.example/api/v1/stops"), /relativní cestu \/api\//);
    assert.equal(called, false);
});

test("surfaces antiforgery errors with status and body", async () => {
    globalThis.fetch = async () => new Response("token se nepodařilo načíst", {
        status: 500
    });

    await assert.rejects(
        apiRequest("/api/v1/auth/logout", { method: "POST" }),
        error => error.status === 500 && error.message === "token se nepodařilo načíst",
    );
});
