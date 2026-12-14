import { captureException, init } from '@sentry/browser';
import type { Breadcrumb, ErrorEvent, EventHint } from '@sentry/browser';
import { isAxiosError } from 'axios';

// Addresses here can hold secrets after the "?" or "#": the password reset token, the live-updates access token.
const addressTail = /((?:https?|wss?):\/\/[^\s?#'"]+)[?#][^\s'"]*/g;
const emailAddress = /[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)+/g;

const redact = (text: string) => text.replace(addressTail, '$1').replace(emailAddress, '[email]');
const withoutTail = (address: string) => address.split(/[?#]/)[0];

function beforeSend(event: ErrorEvent, hint: EventHint): ErrorEvent | null {
    // A request the API turned down, or a lost connection. Real server faults are reported by the API itself.
    if (isAxiosError(hint.originalException)) return null;

    if (event.request) {
        event.request = { url: event.request.url && withoutTail(event.request.url) };
    }
    if (event.message) event.message = redact(event.message);
    for (const exception of event.exception?.values ?? []) {
        if (exception.value) exception.value = redact(exception.value);
    }
    return event;
}

function beforeBreadcrumb(breadcrumb: Breadcrumb): Breadcrumb | null {
    // Console lines and clicked elements can carry tokens, names and titles; page changes and requests are enough.
    if (breadcrumb.category === 'console' || breadcrumb.category?.startsWith('ui.')) return null;

    for (const key of ['url', 'from', 'to']) {
        const value: unknown = breadcrumb.data?.[key];
        if (typeof value === 'string') breadcrumb.data![key] = withoutTail(value);
    }
    if (breadcrumb.message) breadcrumb.message = redact(breadcrumb.message);
    return breadcrumb;
}

export function start(dsn: string) {
    init({
        dsn,
        // Nothing about the visitor: no address, cookies, headers, bodies or query strings.
        dataCollection: {
            userInfo: false,
            cookies: false,
            httpHeaders: false,
            httpBodies: [],
            urlQueryParams: false,
            stackFrameVariables: false,
        },
        // Errors only: without this every visit is also sent, as a "session".
        integrations: (defaults) => defaults.filter((integration) => integration.name !== 'BrowserSession'),
        beforeSend,
        beforeBreadcrumb,
    });
}

export function capture(error: unknown) {
    captureException(error);
}
