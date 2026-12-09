import { useState } from 'react';
import type { Announcement } from '../../api/resources.ts';
import { AnnouncementIcon, ChevronLeftIcon, ChevronRightIcon } from '../ui/icons.tsx';

const arrow = 'btn btn-circle btn-ghost btn-sm text-primary-content hover:bg-primary-content/15';

/** The band at the foot of the hero: one announcement at a time. It stays when there is none to show. */
export function AnnouncementBar({ announcements }: { announcements: Announcement[] }) {
    const [index, setIndex] = useState(0);
    const total = announcements.length;
    // The list can get shorter between fetches, so the position wraps round it.
    const shown = total ? index % total : 0;
    const current = announcements[shown];
    const step = (by: number) => setIndex((shown + by + total) % total);

    return (
        <div role="region" aria-label="Latest announcements" className="bg-primary text-primary-content">
            <div className="mx-auto flex min-h-24 max-w-6xl items-center gap-3 px-4 py-4 md:gap-6">
                <AnnouncementIcon className="h-7 w-7 shrink-0" />
                {current ? (
                    // A new key for each announcement, so that each one slides in.
                    <p key={current.id} aria-live="polite" className="announcement-in min-w-0 flex-1 text-base md:text-lg">
                        <a href="#announcements" className="link link-hover line-clamp-2 font-semibold sm:line-clamp-1">
                            {current.title}
                        </a>
                        <time className="block text-sm opacity-80" dateTime={current.createdAt}>
                            {new Date(current.createdAt).toLocaleDateString(undefined, { dateStyle: 'medium' })}
                        </time>
                    </p>
                ) : (
                    <p className="flex-1 text-base md:text-lg">No announcements right now.</p>
                )}
                {total > 1 && (
                    <div className="flex shrink-0 items-center">
                        <button type="button" className={arrow} aria-label="Previous announcement" onClick={() => step(-1)}>
                            <ChevronLeftIcon className="h-5 w-5" />
                        </button>
                        <span className="text-sm tabular-nums opacity-80">
                            {shown + 1} / {total}
                        </span>
                        <button type="button" className={arrow} aria-label="Next announcement" onClick={() => step(1)}>
                            <ChevronRightIcon className="h-5 w-5" />
                        </button>
                    </div>
                )}
            </div>
        </div>
    );
}
