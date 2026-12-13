import { useState } from 'react';
import type { FilterOption } from './useBookFilters.ts';

interface CheckListProps {
    title: string;
    options: FilterOption[];
    ticked: string[];
    onToggle: (id: string) => void;
    onClear: () => void;
    /** Adds a box that narrows a long list down by name. */
    searchPlaceholder?: string;
    /** How tall the list may grow before it scrolls. */
    listClassName?: string;
}

/** A shop-style checklist: tick any number of lines, each with how many books it holds. */
export function CheckList({ title, options, ticked, onToggle, onClear, searchPlaceholder, listClassName = '' }: CheckListProps) {
    const [term, setTerm] = useState('');
    const needle = term.trim().toLowerCase();
    const shown = needle ? options.filter(option => option.name.toLowerCase().includes(needle)) : options;

    return (
        <section aria-label={title}>
            <div className="flex items-center justify-between gap-2">
                <h2 className="font-semibold">{title}</h2>
                {ticked.length > 0 && (
                    <button type="button" className="link text-sm" aria-label={`Clear ${title.toLowerCase()}`} onClick={onClear}>
                        Clear
                    </button>
                )}
            </div>
            {searchPlaceholder && (
                <input
                    type="search"
                    className="input input-sm mt-2 w-full"
                    placeholder={searchPlaceholder}
                    aria-label={searchPlaceholder}
                    value={term}
                    onChange={event => setTerm(event.target.value)}
                />
            )}
            <ul className={`mt-2 overflow-y-auto ${listClassName}`}>
                {shown.map(option => (
                    <li key={option.id}>
                        <label className="flex cursor-pointer items-center gap-3 rounded-field px-1 py-1.5 text-sm hover:bg-base-300">
                            <input
                                type="checkbox"
                                className="checkbox checkbox-sm checkbox-primary rounded-sm bg-base-100"
                                checked={ticked.includes(option.id)}
                                onChange={() => onToggle(option.id)}
                            />
                            <span className="min-w-0 flex-1">{option.name}</span>
                            <span className="text-xs opacity-60">{option.count}</span>
                        </label>
                    </li>
                ))}
                {shown.length === 0 && <li className="px-1 py-1.5 text-sm opacity-60">Nothing matches.</li>}
            </ul>
        </section>
    );
}
