// Website crashes go to Sentry when VITE_SENTRY_DSN is set when the site is built (see DEPLOY.md). With no address the
// Sentry code is never loaded and nothing is sent.
const dsn = import.meta.env.VITE_SENTRY_DSN as string | undefined;

let client: Promise<typeof import('./sentryClient.ts') | null> | undefined;

/** Loads Sentry, which then also catches errors thrown outside React. Loaded on demand to stay out of the main bundle. */
export function startErrorReporting() {
    if (!dsn) return;
    client ??= import('./sentryClient.ts').then(
        (sentry) => {
            sentry.start(dsn);
            return sentry;
        },
        // A blocked or missing script must not break the site.
        () => null,
    );
}

/** For errors React catches itself, which never reach the browser's own error handler. */
export function reportError(error: unknown) {
    void client?.then((sentry) => sentry?.capture(error));
}
