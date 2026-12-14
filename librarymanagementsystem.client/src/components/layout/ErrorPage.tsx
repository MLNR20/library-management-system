import { useEffect } from 'react';
import { useRouteError } from 'react-router';
import { reportError } from '../../lib/errorReporting.ts';

/** Shown in place of a page that crashed, or whose code could not be downloaded (as happens just after an update). */
export function ErrorPage() {
    const error = useRouteError();

    useEffect(() => {
        reportError(error);
    }, [error]);

    return (
        <main className="flex min-h-screen flex-col items-center justify-center gap-4 p-6 text-center">
            <h1 className="text-2xl font-bold">Something went wrong</h1>
            <p className="max-w-md opacity-70">This page could not be shown. Reloading usually fixes it.</p>
            <div className="flex flex-wrap justify-center gap-3">
                <button type="button" className="btn btn-primary" onClick={() => window.location.reload()}>
                    Reload the page
                </button>
                {/* A full load, not a router link, so the app starts afresh. */}
                <a className="btn btn-ghost" href="/">
                    Go to the home page
                </a>
            </div>
        </main>
    );
}
