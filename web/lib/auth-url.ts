export interface GoogleStartOptions {
    returnUrl?: string;
    rememberMe?: boolean;
}

/**
 * Ověří, že návratová adresa zůstává relativní cestou na našem webu.
 * Stejné pravidlo musí platit i na backendu.
 */
export function isSafeReturnUrl(value: string): boolean {
    const candidate = value.trim();
    return candidate.length > 0
        && candidate.startsWith("/")
        && !candidate.startsWith("//")
        && !candidate.includes("\\")
        && ![...candidate].some((character) => character.charCodeAt(0) < 32);
}

function normalizeReturnUrl(value: string | undefined): string {
    if (!value) {
        return "/";
    }

    if (!isSafeReturnUrl(value)) {
        throw new Error("Návratová adresa musí být relativní cesta na tomto webu.");
    }

    return value.trim();
}

/**
 * Vytvoří URL pro plnohodnotnou navigaci prohlížeče na začátek Google toku.
 * Nikdy ji nevolat přes fetch: odpovědí je přesměrování na Google.
 */
export function getGoogleStartUrl(options: GoogleStartOptions = {}): string {
    const params = new URLSearchParams({
        return_url: normalizeReturnUrl(options.returnUrl),
        remember_me: options.rememberMe ? "true" : "false",
    });

    return `/api/v1/auth/google/start?${params.toString()}`;
}
