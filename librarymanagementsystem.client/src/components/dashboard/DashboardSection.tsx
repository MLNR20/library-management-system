import type { ReactNode } from 'react';
import type { Category } from './categories.ts';

// Whole class names, so Tailwind can see them.
const MARKS = {
    primary: 'bg-primary',
    warning: 'bg-warning',
    info: 'bg-info',
    accent: 'bg-accent',
    neutral: 'bg-base-content/40',
} as const satisfies Record<Category['tone'], string>;

function Mark({ tone }: { tone: Category['tone'] }) {
    return <span aria-hidden="true" className={`size-2.5 shrink-0 rounded-full ${MARKS[tone]}`} />;
}

export function DashboardSection({ category, children }: { category: Category; children: ReactNode }) {
    const headingId = `${category.id}-heading`;

    return (
        // The margin keeps a jumped-to heading clear of the sticky header.
        <section id={category.id} aria-labelledby={headingId} className="flex min-w-0 scroll-mt-20 flex-col gap-3">
            <h2 id={headingId} className="flex items-center gap-2 border-b border-base-content/10 pb-2 text-sm font-bold tracking-wide uppercase">
                <Mark tone={category.tone} />
                {category.title}
            </h2>
            {children}
        </section>
    );
}

/** Labels at the top of the page that jump to a category. */
export function CategoryLinks({ to }: { to: Category[] }) {
    return (
        <nav aria-label="Dashboard categories" className="flex flex-wrap gap-2">
            {to.map(category => (
                <a key={category.id} href={`#${category.id}`} className="btn btn-sm gap-2 rounded-full">
                    <Mark tone={category.tone} />
                    {category.title}
                </a>
            ))}
        </nav>
    );
}
