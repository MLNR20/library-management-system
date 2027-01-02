import { useState } from 'react';
import { Link } from 'react-router';
import { BookReservationStatus, formatDay, reservationActions, useApproveBookReturn, useBookReservations, useCollectBook } from '../../api/bookReservations.ts';
import { BookingKind, useExpiringSubscriptions, useTodaysBookings } from '../../api/dashboard.ts';
import { useDueLoans } from '../../api/loanInsights.ts';
import { useApproveRoomReservation, useRoomReservations } from '../../api/rooms.ts';
import { formatReservationTime, ReservationStatus } from '../../api/tables.ts';
import { getErrorMessage } from '../../lib/api.ts';
import { ChargeFeeButton } from '../penalties/ChargeFeeButton.tsx';
import { QueueCard } from './QueueCard.tsx';

/** How many overdue loans the summary shows before sending the reader to the full page. */
const SHOWN = 5;

const time = new Intl.DateTimeFormat(undefined, { timeStyle: 'short' });

/** Books a student has reserved that are waiting to be handed over; handing one over opens the loan. */
export function BooksToHandOver() {
    const reservations = useBookReservations();
    const collect = useCollectBook();
    const [error, setError] = useState<string>();

    // Oldest first: the student who reserved longest ago is served first.
    const waiting = (reservations.data ?? [])
        .filter(r => r.status === BookReservationStatus.Reserved)
        .sort((a, b) => a.reservedAtUtc.localeCompare(b.reservedAtUtc));

    return (
        <QueueCard
            title="Books to be borrowed"
            description="Reserved by students and waiting for a librarian to hand over."
            count={reservations.data && waiting.length}
            query={reservations}
            empty={waiting.length === 0}
            emptyMessage="No books are waiting to be handed over."
            actionError={error}
        >
            <table className="table table-sm">
                <thead>
                    <tr>
                        <th>Book and student</th>
                        <th className="hidden sm:table-cell">Reserved</th>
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
                                    <span className="sm:hidden"> · reserved {formatDay(reservation.reservedAtUtc)}</span>
                                </div>
                            </td>
                            <td className="hidden whitespace-nowrap sm:table-cell">{formatDay(reservation.reservedAtUtc)}</td>
                            <td className="text-right">
                                <button
                                    className="btn btn-primary btn-sm"
                                    disabled={collect.isPending || !reservationActions(reservation).canCollect}
                                    onClick={() => {
                                        setError(undefined);
                                        collect.mutate(reservation.id, { onError: err => setError(getErrorMessage(err)) });
                                    }}
                                >
                                    Hand over
                                </button>
                            </td>
                        </tr>
                    ))}
                </tbody>
            </table>
        </QueueCard>
    );
}

/** Reading-room requests no librarian has decided yet. Rejecting (with a reason) is on the room page. */
export function RoomsToApprove() {
    const reservations = useRoomReservations();
    const approve = useApproveRoomReservation();
    const [error, setError] = useState<string>();

    // Oldest request first, as on the room page.
    const pending = (reservations.data ?? [])
        .filter(r => r.status === ReservationStatus.Pending)
        .sort((a, b) => a.requestedAtUtc.localeCompare(b.requestedAtUtc));

    return (
        <QueueCard
            title="Rooms to be approved"
            description="Reading rooms students have asked for, waiting for a librarian."
            count={reservations.data && pending.length}
            badgeClass="badge-warning"
            actions={
                <Link to="/room-reservations" className="link text-sm">
                    Review, reject or see all
                </Link>
            }
            query={reservations}
            empty={pending.length === 0}
            emptyMessage="No rooms are waiting for approval."
            actionError={error}
        >
            <table className="table table-sm">
                <thead>
                    <tr>
                        <th>Room and student</th>
                        <th className="hidden sm:table-cell">When</th>
                        <th />
                    </tr>
                </thead>
                <tbody>
                    {pending.map(reservation => (
                        <tr key={reservation.id}>
                            <td>
                                {reservation.roomName}
                                <div className="text-xs opacity-60">
                                    {reservation.userName}
                                    <span className="block sm:hidden">{formatReservationTime(reservation.startUtc, reservation.endUtc)}</span>
                                </div>
                            </td>
                            <td className="hidden sm:table-cell">{formatReservationTime(reservation.startUtc, reservation.endUtc)}</td>
                            <td className="text-right">
                                <button
                                    className="btn btn-success btn-sm"
                                    disabled={approve.isPending}
                                    onClick={() => {
                                        setError(undefined);
                                        approve.mutate(reservation.id, { onError: err => setError(getErrorMessage(err)) });
                                    }}
                                >
                                    Approve
                                </button>
                            </td>
                        </tr>
                    ))}
                </tbody>
            </table>
        </QueueCard>
    );
}

/** Returns students have asked for; approving one makes the book available again. */
export function ReturnsToApprove() {
    const reservations = useBookReservations();
    const approve = useApproveBookReturn();
    const [error, setError] = useState<string>();

    // Oldest request first, as on the Book returns page.
    const waiting = (reservations.data ?? [])
        .filter(r => r.status === BookReservationStatus.ReturnRequested || reservationActions(r).canCharge)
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
            actionError={error}
        >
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
                                {reservation.borrowingId && reservationActions(reservation).canCharge ? (
                                    <ChargeFeeButton
                                        borrowingId={reservation.borrowingId}
                                        bookTitle={reservation.bookTitle}
                                        borrowerName={reservation.studentName}
                                    />
                                ) : reservation.borrowingId && (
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
