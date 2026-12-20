import { useEffect, useRef } from 'react';
import { ReservationStatus, reservationStatusLabels } from '../../api/tables.ts';
import type { AvailabilitySlot } from './AvailabilityGrid.tsx';
import { HOURS, percentOf, percentOfHour } from './timeScale.ts';

const timeFormatter = new Intl.DateTimeFormat(undefined, { timeStyle: 'short' });
const dayFormatter = new Intl.DateTimeFormat(undefined, { weekday: 'short', day: 'numeric', month: 'short' });

interface Props {
    /** The dates down the side, local yyyy-MM-dd. */
    days: string[];
    /** The table or room shown. */
    rowId: string;
    name: string;
    /** What is taken, by day. A day that is not in the map has not loaded yet. */
    slotsByDay: Map<string, AvailabilitySlot[]>;
    isError: boolean;
    /** The chosen day; it is highlighted and scrolled to. */
    date: string;
    onSelectDay: (date: string) => void;
}

/** One table's or room's days: time runs across, the date runs down. Green is free; amber is requested; red is held. */
export function DailyTimeline({ days, rowId, name, slotsByDay, isError, date, onSelectDay }: Props) {
    const scroller = useRef<HTMLDivElement>(null);

    // Scrolls only the timeline to the chosen day, leaving the page where it is.
    useEffect(() => {
        const box = scroller.current;
        const header = box?.querySelector<HTMLElement>('[data-hours]');
        const row = box?.querySelector<HTMLElement>('[aria-current="true"]');
        if (!box || !header || !row) return;
        box.scrollTo({ top: row.offsetTop - header.offsetHeight, behavior: 'smooth' });
    }, [date]);

    return (
        <section aria-label={`Availability of ${name}`} className="overflow-hidden rounded-box border border-base-content/15">
            {isError && (
                <div role="alert" className="alert alert-error alert-soft m-2">
                    Could not load availability.
                </div>
            )}
            <div ref={scroller} className="relative max-h-[36rem] overflow-auto">
                <div className="min-w-[40rem]">
                    <div data-hours className="sticky top-0 z-10 flex h-9 items-center border-b border-base-content/15 bg-base-200 text-xs" aria-hidden="true">
                        <span className="w-28 shrink-0 px-2 font-medium uppercase opacity-70">Date</span>
                        <div className="relative mx-5 h-full flex-1">
                            {HOURS.map(hour => (
                                <span key={hour} className="absolute top-2.5 -translate-x-1/2 opacity-70" style={{ left: `${percentOfHour(hour)}%` }}>
                                    {hour}:00
                                </span>
                            ))}
                        </div>
                    </div>

                    <ul>
                        {days.map(day => {
                            const chosen = day === date;
                            const slots = slotsByDay.get(day);
                            const label = dayFormatter.format(new Date(`${day}T00:00`));
                            return (
                                <li
                                    key={day}
                                    aria-current={chosen ? 'true' : undefined}
                                    className={`flex items-stretch border-b border-base-content/10 ${chosen ? 'bg-primary/10' : ''}`}
                                >
                                    <button
                                        type="button"
                                        onClick={() => onSelectDay(day)}
                                        className={`w-28 shrink-0 cursor-pointer px-2 text-left text-sm hover:bg-base-200 ${chosen ? 'font-bold' : ''}`}
                                    >
                                        {label}
                                    </button>
                                    <div className="mx-5 flex-1 py-1.5">
                                        <div className={`relative h-8 overflow-hidden rounded ${slots ? 'bg-success/20' : 'skeleton'}`}>
                                            {HOURS.slice(1, -1).map(hour => (
                                                <span
                                                    key={hour}
                                                    aria-hidden="true"
                                                    className="absolute inset-y-0 border-l border-base-content/10"
                                                    style={{ left: `${percentOfHour(hour)}%` }}
                                                />
                                            ))}
                                            {(slots ?? [])
                                                .filter(slot => slot.rowId === rowId)
                                                .map((slot, index) => {
                                                    const left = percentOf(new Date(slot.startUtc), day);
                                                    const right = percentOf(new Date(slot.endUtc), day);
                                                    if (right <= left) return null;
                                                    const description = `${reservationStatusLabels[slot.status]}: ${timeFormatter.format(new Date(slot.startUtc))} – ${timeFormatter.format(new Date(slot.endUtc))}`;
                                                    return (
                                                        <span
                                                            key={`${slot.startUtc}-${index}`}
                                                            title={description}
                                                            aria-label={`${label} ${description}`}
                                                            role="img"
                                                            className={`absolute inset-y-0 ${slot.status === ReservationStatus.Approved ? 'bg-error' : 'bg-warning'}`}
                                                            style={{ left: `${left}%`, width: `${right - left}%` }}
                                                        />
                                                    );
                                                })}
                                        </div>
                                    </div>
                                </li>
                            );
                        })}
                    </ul>
                </div>
            </div>
        </section>
    );
}
