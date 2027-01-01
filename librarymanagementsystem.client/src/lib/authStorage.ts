// Mirrors the Dtos in LibraryManagementSystem.Server/Dtos/Auth.
export interface AuthUser {
    id: string;
    userName: string;
    /** Empty for accounts made before names were collected. */
    firstName: string;
    lastName: string;
    email: string;
}

/**
 * What the page knows about a sign-in. The tokens themselves are HttpOnly cookies that scripts cannot read: the browser
 * keeps and sends them.
 */
export interface AuthSession {
    /** When the access token stops working. After that the refresh token gets a new one. */
    expiresAtUtc: string;
    user: AuthUser;
    roles: string[];
}

const STORAGE_KEY = 'lms.auth';

/** The saved session, or null when there is none or it is unreadable. Its access token may have expired: see refreshSession. */
export function loadSession(): AuthSession | null {
    try {
        const raw = localStorage.getItem(STORAGE_KEY);
        if (!raw) return null;
        const session = JSON.parse(raw) as AuthSession;
        // A session saved while the tokens were kept here: remove them from storage and sign in again.
        if (!session.user || 'accessToken' in session || 'refreshToken' in session) {
            clearSession();
            return null;
        }
        return session;
    } catch {
        return null;
    }
}

export function saveSession(session: AuthSession): void {
    try {
        localStorage.setItem(STORAGE_KEY, JSON.stringify(session));
    } catch {
        // Storage can be unavailable (private mode); the session then lasts until the page reloads.
    }
}

export function clearSession(): void {
    try {
        localStorage.removeItem(STORAGE_KEY);
    } catch {
        // Nothing to clear.
    }
}
