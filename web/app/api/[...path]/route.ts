import type { NextRequest } from "next/server";

const HOP_BY_HOP_HEADERS = new Set([
    "connection",
    "keep-alive",
    "proxy-authenticate",
    "proxy-authorization",
    "te",
    "trailer",
    "transfer-encoding",
    "upgrade",
]);

const BLOCKED_REQUEST_HEADERS = new Set([
    "host",
    "content-length",
    "accept-encoding",
    "x-api-key",
    "forwarded",
    "x-forwarded-for",
    "x-forwarded-host",
    "x-forwarded-proto",
]);

const BLOCKED_RESPONSE_HEADERS = new Set([
    "content-encoding",
    "content-length",
    "set-cookie",
]);

function getApiBaseUrl(): URL {
    const raw = process.env.FOURWAY_API_URL ?? "http://localhost:8080";
    const url = new URL(raw);

    if (url.protocol !== "http:" && url.protocol !== "https:") {
        throw new Error("FOURWAY_API_URL must use http or https.");
    }

    return url;
}

function getApiKey(): string {
    const key = process.env.FOURWAY_API_KEY;
    if (!key) {
        throw new Error("FOURWAY_API_KEY is not configured.");
    }

    return key;
}

async function proxyRequest(request: NextRequest): Promise<Response> {
    const apiUrl = getApiBaseUrl();
    const upstreamUrl = new URL(apiUrl);

    const apiPath = request.nextUrl.pathname.slice("/api".length);
    const basePath = apiUrl.pathname.replace(/\/$/, "");
    upstreamUrl.pathname = `${basePath}${apiPath}`;
    upstreamUrl.search = request.nextUrl.search;

    const headers = new Headers();
    request.headers.forEach((value, name) => {
        const lowerName = name.toLowerCase();
        if (
            HOP_BY_HOP_HEADERS.has(lowerName) ||
            BLOCKED_REQUEST_HEADERS.has(lowerName)
        ) {
            return;
        }

        headers.append(name, value);
    });

    headers.set("X-Api-Key", getApiKey());

    const forwardedFor =
        request.headers.get("x-forwarded-for") ?? request.headers.get("x-real-ip");
    if (forwardedFor) {
        headers.set("X-Forwarded-For", forwardedFor);
    }

    const forwardedProto =
        request.headers.get("x-forwarded-proto") ??
        request.nextUrl.protocol.replace(/:$/, "");
    headers.set("X-Forwarded-Proto", forwardedProto);

    let body: ArrayBuffer | undefined;
    if (request.method !== "GET" && request.method !== "HEAD") {
        const buffer = await request.arrayBuffer();
        if (buffer.byteLength > 0) {
            body = buffer;
        }
    }

    let upstreamResponse: Response;
    try {
        upstreamResponse = await fetch(upstreamUrl, {
            method: request.method,
            headers,
            body,
            redirect: "manual",
            cache: "no-store",
            signal: request.signal,
        });
    } catch (error) {
        if (request.signal.aborted) {
            throw error;
        }

        console.error("Failed to reach the Fourway API.", error);
        return Response.json(
            { error: "API není momentálně dostupné." },
            {
                status: 502,
                headers: { "Cache-Control": "no-store" },
            },
        );
    }

    const responseHeaders = new Headers();
    upstreamResponse.headers.forEach((value, name) => {
        const lowerName = name.toLowerCase();
        if (
            HOP_BY_HOP_HEADERS.has(lowerName) ||
            BLOCKED_RESPONSE_HEADERS.has(lowerName)
        ) {
            return;
        }

        responseHeaders.append(name, value);
    });

    for (const cookie of upstreamResponse.headers.getSetCookie()) {
        responseHeaders.append("Set-Cookie", cookie);
    }

    const bodyAllowed =
        request.method !== "HEAD" &&
        ![204, 205, 304].includes(upstreamResponse.status);
    const responseBody = bodyAllowed
        ? await upstreamResponse.arrayBuffer()
        : null;

    return new Response(responseBody, {
        status: upstreamResponse.status,
        statusText: upstreamResponse.statusText,
        headers: responseHeaders,
    });
}

function handle(request: NextRequest): Promise<Response> {
    return proxyRequest(request).catch((error: unknown) => {
        console.error("Unexpected error in the Fourway API proxy.", error);
        return Response.json(
            { error: "API není momentálně dostupné." },
            {
                status: 500,
                headers: { "Cache-Control": "no-store" },
            },
        );
    });
}

export function GET(request: NextRequest) {
    return handle(request);
}

export function HEAD(request: NextRequest) {
    return handle(request);
}

export function POST(request: NextRequest) {
    return handle(request);
}

export function PUT(request: NextRequest) {
    return handle(request);
}

export function PATCH(request: NextRequest) {
    return handle(request);
}

export function DELETE(request: NextRequest) {
    return handle(request);
}

export function OPTIONS(request: NextRequest) {
    return handle(request);
}
