import { BookReservationStatus, useBookReservations } from '../../api/bookReservations.ts';
import { useDueCounts } from '../../api/loanInsights.ts';
import { useRoomReservations } from '../../api/rooms.ts';
import { ReservationStatus } from '../../api/tables.ts';

/** How many things the "Needs your attention" cards hold between them. Reads what the cards already fetch. */
export function useAttentionCount() {
    const books = useBookReservations().data ?? [];
    const rooms = useRoomReservations().data ?? [];
    const overdue = useDueCounts().data?.overdue ?? 0;

    return (
        books.filter(r => r.status === BookReservationStatus.Reserved || r.status === BookReservationStatus.ReturnRequested).length +
        rooms.filter(r => r.status === ReservationStatus.Pending).length +
        overdue
    );
}
