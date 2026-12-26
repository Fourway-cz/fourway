import { strict as assert } from "node:assert";
import { test } from "node:test";
import { getGoogleStartUrl, isSafeReturnUrl } from "./auth-url.ts";

test("builds the Google start URL with a safe return path", () => {
    assert.equal(
        getGoogleStartUrl({ returnUrl: "/search?from=Praha", rememberMe: true }),
        "/api/v1/auth/google/start?return_url=%2Fsearch%3Ffrom%3DPraha&remember_me=true",
    );
});

test("uses the root path by default", () => {
    assert.equal(
        getGoogleStartUrl(),
        "/api/v1/auth/google/start?return_url=%2F&remember_me=false",
    );
});

test("rejects absolute and protocol-relative return URLs", () => {
    assert.equal(isSafeReturnUrl("/search"), true);
    assert.equal(isSafeReturnUrl("//evil.example"), false);
    assert.equal(isSafeReturnUrl("https://evil.example"), false);
    assert.equal(isSafeReturnUrl("/\\evil.example"), false);
    assert.equal(isSafeReturnUrl(""), false);
    assert.throws(() => getGoogleStartUrl({ returnUrl: "https://evil.example" }));
});
