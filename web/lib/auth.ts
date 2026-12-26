import { apiRequest } from "./api";

export { getGoogleStartUrl, isSafeReturnUrl } from "./auth-url";
export type { GoogleStartOptions } from "./auth-url";

export interface CurrentUser {
    id: string;
    email: string;
    email_confirmed: boolean;
    roles: string[];
}

export async function getCurrentUser(signal?: AbortSignal): Promise<CurrentUser | null> {
    const response = await apiRequest("/api/v1/auth/me", { signal });

    if (response.status === 401) {
        return null;
    }

    if (!response.ok) {
        const detail = await response.text();
        throw Object.assign(
            new Error(detail || `Načtení uživatele selhalo (${response.status}).`),
            { status: response.status },
        );
    }

    return response.json() as Promise<CurrentUser>;
}

export async function logout(): Promise<void> {
    const response = await apiRequest("/api/v1/auth/logout", { method: "POST" });

    if (!response.ok) {
        const detail = await response.text();
        throw Object.assign(
            new Error(detail || `Odhlášení selhalo (${response.status}).`),
            { status: response.status },
        );
    }
}
