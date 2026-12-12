import { useDueCounts } from '../../api/loanInsights.ts';
import { StatCard } from '../ui/Card.tsx';
import { ClockIcon, WarningIcon } from '../ui/icons.tsx';

/** The overdue and due-soon totals as two icon cards; the caller's grid places them. */
export function DueStatCards() {
    const counts = useDueCounts().data;
    const days = counts?.dueSoonDays;

    return (
        <>
            <StatCard label="Overdue" value={counts?.overdue ?? '—'} hint="Past the due date" icon={<WarningIcon />} tone="error" />
            <StatCard
                label="Due soon"
                value={counts?.dueSoon ?? '—'}
                hint={days === undefined ? 'Due in the next few days' : `Due within ${days} ${days === 1 ? 'day' : 'days'}`}
                icon={<ClockIcon />}
                tone="warning"
            />
        </>
    );
}
