import { useQuery } from '@tanstack/react-query';
import { api } from '../lib/api.ts';

// Mirrors Dtos/Dashboard on the server. Staff only.

/** Numeric values match the server's BookingKind enum. */
export const BookingKind = { Table: 0, Room: 1 } as const;

export interface Booking {
    id: string;
    kind: (typeof BookingKind)[keyof typeof BookingKind];
    name: string;
    userName: string;
    startUtc: string;
    endUtc: string;
}

export interface ExpiringSubscription {
    subscriptionId: string;
    userName: string;
    /** Empty for accounts made before names existed. */
    fullName: string;
    email: string;
    expiresAtUtc: string;
}

export interface BookRankingsData {
    mostBorrowed: { bookId: string; title: string; borrowCount: number }[];
    neverBorrowedCount: number;
    /** Only the longest-held few of them. */
    neverBorrowed: { bookId: string; title: string; dateAcquired: string }[];
}

export const bookingsKey = ['dashboard-bookings'] as const;
export const bookRankingsKey = ['dashboard-books'] as const;

/** Approved table and room reservations for today, in this browser's time zone. */
export function useTodaysBookings() {
    return useQuery({
        queryKey: bookingsKey,
        // "Today" is worked out at each fetch, so a dashboard left open moves on after midnight.
        queryFn: async () => {
            const from = new Date();
            from.setHours(0, 0, 0, 0);
            const to = new Date(from);
            to.setDate(to.getDate() + 1);
            const params = { from: from.toISOString(), to: to.toISOString() };
            return (await api.get<Booking[]>('/dashboard/bookings', { params })).data;
        },
        refetchInterval: 60 * 1000,
    });
}

export function useExpiringSubscriptions(days: number) {
    return useQuery({
        queryKey: ['dashboard-subscriptions', days],
        queryFn: async () => (await api.get<ExpiringSubscription[]>('/dashboard/expiring-subscriptions', { params: { days } })).data,
    });
}

export function useBookRankings() {
    return useQuery({
        queryKey: bookRankingsKey,
        queryFn: async () => (await api.get<BookRankingsData>('/dashboard/books')).data,
    });
}
