import type { AuthSession } from '../lib/authStorage.ts';

/**
 * The password (or Google) was accepted, but the account also wants a code from its authenticator app. `retry` sends the
 * same sign-in again with the code, so the person is not asked for the first step twice.
 */
export class TwoFactorRequiredError extends Error {
    readonly retry: (code: string, rememberDevice: boolean) => Promise<AuthSession>;

    constructor(message: string, retry: (code: string, rememberDevice: boolean) => Promise<AuthSession>) {
        super(message);
        this.name = 'TwoFactorRequiredError';
        this.retry = retry;
    }
}
