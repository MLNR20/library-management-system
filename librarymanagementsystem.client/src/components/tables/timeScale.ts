/** The hours the availability views show, in the viewer's local time. */
export const DAY_START_HOUR = 8;
export const DAY_END_HOUR = 22;
export const HOURS = Array.from({ length: DAY_END_HOUR - DAY_START_HOUR + 1 }, (_, i) => DAY_START_HOUR + i);

/** Where an hour of the day falls across the visible hours, as a percentage. */
export const percentOfHour = (hour: number) => ((hour - DAY_START_HOUR) / (DAY_END_HOUR - DAY_START_HOUR)) * 100;

/** Position of an instant on `date` (local yyyy-MM-dd), as a percentage of the visible hours (clamped to them). */
export function percentOf(instant: Date, date: string) {
    const midnight = new Date(`${date}T00:00`).getTime();
    return Math.min(100, Math.max(0, percentOfHour((instant.getTime() - midnight) / 3600000)));
}
