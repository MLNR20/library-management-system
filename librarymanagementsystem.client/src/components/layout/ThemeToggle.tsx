import { useDarkTheme } from './useDarkTheme.ts';

/** The header's dark theme switch. The word beside it is dropped on phones to save room. */
export function ThemeToggle() {
    const [dark, setDark] = useDarkTheme();

    return (
        <label className="flex flex-none cursor-pointer items-center gap-2 pr-2 text-sm">
            <span className="hidden sm:inline">Dark</span>
            <input
                type="checkbox"
                className="toggle"
                checked={dark}
                onChange={event => setDark(event.target.checked)}
                aria-label="Dark theme"
            />
        </label>
    );
}
