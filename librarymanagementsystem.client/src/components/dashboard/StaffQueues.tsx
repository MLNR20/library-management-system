import { useState } from 'react';
import { Link } from 'react-router';
import { BookReservationStatus, formatDay, reservationActions, useApproveBookReturn, useBookReservations } from '../../api/bookReservations.ts';
import { BookingKind, useExpiringSubscriptions, useTodaysBookings } from '../../api/dashboard.ts';
import { useDueLoans } from '../../api/loanInsights.ts';
import { getErrorMessage } from '../../lib/api.ts';
import { QueueCard } from './QueueCard.tsx';

/** How many overdue loans the summary shows before sending the reader to the full page. */
const SHOWN = 5;

const time = new Intl.DateTimeFormat(undefined, { timeStyle: 'short' });

/** Returns students have asked for; approving one makes the book available again. */
export function ReturnsToApprove() {
    const reservations = useBookReservations();
    const approve = useApproveBookReturn();
    const [error, setError] = useState<string>();

    // Oldest request first, as on the Book returns page.
    const waiting = (reservations.data ?? [])
        .filter(r => r.status === BookReservationStatus.ReturnRequested)
        .sort((a, b) => (a.returnRequestedAtUtc ?? '').localeCompare(b.returnRequestedAtUtc ?? ''));

    return (
        <QueueCard
            title="Returns to approve"
            description="Books students say they have brought back."
            count={reservations.data && waiting.length}
            badgeClass="badge-secondary"
            actions={
                <Link to="/book-returns" className="link text-sm">
                    See all returns
                </Link>
            }
            query={reservations}
            empty={waiting.length === 0}
            emptyMessage="No returns are waiting for approval."
        >
            {error && (
                <div role="alert" className="alert alert-error alert-soft mb-2">
                    {error}
                </div>
            )}
            <table className="table table-sm">
                <thead>
                    <tr>
                        <th>Book and reader</th>
                        <th className="hidden sm:table-cell">Asked</th>
                        <th />
                    </tr>
                </thead>
                <tbody>
                    {waiting.map(reservation => (
                        <tr key={reservation.id}>
                            <td>
                                {reservation.bookTitle}
                                <div className="text-xs opacity-60">
                                    {reservation.studentName}
                                    {reservation.returnRequestedAtUtc && (
                                        <span className="sm:hidden"> · asked {formatDay(reservation.returnRequestedAtUtc)}</span>
                                    )}
                                </div>
                            </td>
                            <td className="hidden whitespace-nowrap sm:table-cell">
                                {reservation.returnRequestedAtUtc && formatDay(reservation.returnRequestedAtUtc)}
                            </td>
                            <td className="text-right">
                                {reservation.borrowingId && (
                                    <button
                                        className="btn btn-success btn-sm"
                                        disabled={approve.isPending || !reservationActions(reservation).canApproveReturn}
                                        onClick={() => {
                                            setError(undefined);
                                            approve.mutate(reservation.borrowingId!, { onError: err => setError(getErrorMessage(err)) });
                                        }}
                                    >
                                        Approve
                                    </button>
                                )}
                            </td>
                        </tr>
                    ))}
                </tbody>
            </table>
        </QueueCard>
    );
}

/** The longest overdue loans, and how many more are about to fall due. */
export function LoanFollowUp() {
    const due = useDueLoans();
    const overdue = due.data?.overdue ?? [];

    return (
        <QueueCard
            title="Overdue loans"
            description={
                due.data
                    ? `The longest overdue first. Also due within ${due.data.dueSoonDays} days: ${due.data.dueSoon.length}.`
                    : 'Books that are late.'
            }
            count={due.data && overdue.length}
            badgeClass="badge-error"
            actions={
                <Link to="/due-loans" className="link text-sm">
                    See due and overdue
                </Link>
            }
            query={due}
            empty={overdue.length === 0}
            emptyMessage="No loans are overdue."
        >
            <table className="table table-sm">
                <thead>
                    <tr>
                        <th>Book and reader</th>
                        <th className="text-right">Days late</th>
                        <th className="text-right">Penalty</th>
                    </tr>
                </thead>
                <tbody>
                    {overdue.slice(0, SHOWN).map(loan => (
                        <tr key={loan.id}>
                            <td>
                                {loan.bookTitle}
                                <div className="text-xs opacity-60">{loan.userName}</div>
                            </td>
                            <td className="text-right">{loan.overdueDays}</td>
                            <td className="text-right">{loan.penaltyAmount.toFixed(2)}</td>
                        </tr>
                    ))}
                </tbody>
            </table>
        </QueueCard>
    );
}

/** Approved table and room reservations for today. */
export function TodaysBookings() {
    const bookings = useTodaysBookings();
    const items = bookings.data ?? [];

    return (
        <QueueCard
            title="Today's bookings"
            description="Approved table and reading-room reservations."
            count={bookings.data && items.length}
            actions={
                <Link to="/room-calendar" className="link text-sm">
                    Room calendar
                </Link>
            }
            query={bookings}
            empty={items.length === 0}
            emptyMessage="Nothing is booked today."
        >
            <table className="table table-sm">
                <thead>
                    <tr>
                        <th>Time</th>
                        <th>Table or room</th>
                        <th className="hidden sm:table-cell">Reader</th>
                    </tr>
                </thead>
                <tbody>
                    {items.map(booking => (
                        <tr key={booking.id}>
                            <td className="sm:whitespace-nowrap">
                                {time.format(new Date(booking.startUtc))} – {time.format(new Date(booking.endUtc))}
                            </td>
                            <td>
                                {booking.name}
                                <div className="text-xs opacity-60">
                                    {booking.kind === BookingKind.Room ? 'Reading room' : 'Table'}
                                    <span className="sm:hidden"> · {booking.userName}</span>
                                </div>
                            </td>
                            <td className="hidden sm:table-cell">{booking.userName}</td>
                        </tr>
                    ))}
                </tbody>
            </table>
        </QueueCard>
    );
}

/** Memberships that run out within a week, so a librarian can prompt a renewal. */
export function ExpiringSubscriptions() {
    const subscriptions = useExpiringSubscriptions(7);
    const items = subscriptions.data ?? [];

    return (
        <QueueCard
            title="Subscriptions expiring"
            description="Running out within the next 7 days."
            count={subscriptions.data && items.length}
            badgeClass="badge-warning"
            query={subscriptions}
            empty={items.length === 0}
            emptyMessage="No subscriptions expire this week."
        >
            <table className="table table-sm">
                <thead>
                    <tr>
                        <th>Member</th>
                        <th>Expires</th>
                    </tr>
                </thead>
                <tbody>
                    {items.map(item => (
                        <tr key={item.subscriptionId}>
                            <td>
                                {item.fullName || item.userName}
                                <div className="text-xs opacity-60">{item.email}</div>
                            </td>
                            <td className="whitespace-nowrap">{formatDay(item.expiresAtUtc)}</td>
                        </tr>
                    ))}
                </tbody>
            </table>
        </QueueCard>
    );
}
