import { useState } from 'react';
import type { ReactNode } from 'react';
import type { Category } from './categories.ts';

// Whole class names, so Tailwind can see them.
const MARKS = {
    warning: 'bg-warning',
    info: 'bg-info',
    accent: 'bg-accent',
    neutral: 'bg-base-content/40',
} as const satisfies Record<Category['tone'], string>;

const BADGES = {
    warning: 'badge-warning',
    info: 'badge-info',
    accent: 'badge-accent',
    neutral: 'badge-neutral',
} as const satisfies Record<Category['tone'], string>;

function Mark({ tone }: { tone: Category['tone'] }) {
    return <span aria-hidden="true" className={`size-2.5 shrink-0 rounded-full ${MARKS[tone]}`} />;
}

export function DashboardSection({ category, children }: { category: Category; children: ReactNode }) {
    const headingId = `${category.id}-heading`;

    return (
        <section aria-labelledby={headingId} className="flex min-w-0 flex-col gap-3">
            <h2 id={headingId} className="flex items-center gap-2 border-b border-base-content/10 pb-2 text-sm font-bold tracking-wide uppercase">
                <Mark tone={category.tone} />
                {category.title}
            </h2>
            {children}
        </section>
    );
}

export interface DashboardTab {
    category: Category;
    /** A count shown on the tab, so it is seen while another tab is open. Zero is not shown. */
    badge?: number;
    content: ReactNode;
}

/** Categories that share one place on the page. The first tab is open to begin with. */
export function DashboardTabs({ tabs }: { tabs: DashboardTab[] }) {
    const [active, setActive] = useState(tabs[0].category.id);
    const current = tabs.find(tab => tab.category.id === active) ?? tabs[0];

    return (
        <section className="flex min-w-0 flex-col gap-4">
            <div role="tablist" aria-label="Dashboard views" className="tabs tabs-border flex-nowrap border-b border-base-content/10">
                {tabs.map(({ category, badge }) => {
                    const selected = category.id === current.category.id;

                    return (
                        <button
                            key={category.id}
                            type="button"
                            role="tab"
                            id={`${category.id}-tab`}
                            aria-selected={selected}
                            aria-controls={`${category.id}-panel`}
                            // On phones the tabs share the width, in smaller type and without the dots, so each title stays short.
                            className={`tab h-auto flex-auto flex-nowrap gap-1.5 px-1 py-2 text-xs font-semibold sm:flex-none sm:gap-2 sm:px-3 sm:text-sm ${selected ? 'tab-active' : ''}`}
                            onClick={() => setActive(category.id)}
                        >
                            <span className="hidden sm:contents">
                                <Mark tone={category.tone} />
                            </span>
                            {category.title}
                            {!!badge && <span className={`badge badge-sm ${BADGES[category.tone]}`}>{badge}</span>}
                        </button>
                    );
                })}
            </div>
            <div role="tabpanel" id={`${current.category.id}-panel`} aria-labelledby={`${current.category.id}-tab`}>
                {current.content}
            </div>
        </section>
    );
}
