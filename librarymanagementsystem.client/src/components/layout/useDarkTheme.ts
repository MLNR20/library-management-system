import { useEffect, useState } from 'react';

const STORAGE_KEY = 'lms.theme';

/** The theme the user picked last time, or the system preference if they never picked one. */
function initialDark() {
    try {
        const stored = localStorage.getItem(STORAGE_KEY);
        if (stored === 'dark' || stored === 'light') return stored === 'dark';
    } catch {
        // Storage is blocked; fall back to the system preference.
    }
    return window.matchMedia('(prefers-color-scheme: dark)').matches;
}

/** Dark/light switch that remembers the user's choice and applies itself to the whole page. */
export function useDarkTheme() {
    const [dark, setDark] = useState(initialDark);

    useEffect(() => {
        document.documentElement.dataset.theme = dark ? 'dark' : 'light';
    }, [dark]);

    // Only a choice made with the switch is saved, so until then the app keeps following the system.
    const chooseDark = (value: boolean) => {
        try {
            localStorage.setItem(STORAGE_KEY, value ? 'dark' : 'light');
        } catch {
            // Preference just won't persist.
        }
        setDark(value);
    };

    return [dark, chooseDark] as const;
}
