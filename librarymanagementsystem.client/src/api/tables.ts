import { useMutation, useQueries, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../lib/api.ts';
import { createCrudHooks } from '../lib/crud.ts';
import { bookingsKey } from './dashboard.ts';

// Mirrors Dtos/Reservations in LibraryManagementSystem.Server.

export interface StudyTable {
    id: string;
    name: string;
    seats: number;
    /** An inactive table is out of service and cannot be reserved. */
    isActive: boolean;
    /** Null when the table is not assigned to a section; otherwise a reading room. */
    sectionId: string | null;
    sectionName: string | null;
}
export interface StudyTableRequest {
    name: string;
    seats: number;
    isActive: boolean;
    /** Must be a reading room when given. */
    sectionId: string | null;
}

/** Numeric values match the server's ReservationStatus enum. */
export const ReservationStatus = {
    Pending: 0,
    Approved: 1,
    Rejected: 2,
    Cancelled: 3,
} as const;
export type ReservationStatus = (typeof ReservationStatus)[keyof typeof ReservationStatus];

export const reservationStatusLabels: Record<ReservationStatus, string> = {
    [ReservationStatus.Pending]: 'Waiting for approval',
    [ReservationStatus.Approved]: 'Approved',
    [ReservationStatus.Rejected]: 'Rejected',
    [ReservationStatus.Cancelled]: 'Cancelled',
};

export const reservationStatusBadges: Record<ReservationStatus, string> = {
    [ReservationStatus.Pending]: 'badge-warning',
    [ReservationStatus.Approved]: 'badge-success',
    [ReservationStatus.Rejected]: 'badge-error',
    [ReservationStatus.Cancelled]: 'badge-neutral',
};

export interface TableReservation {
    id: string;
    tableId: string;
    tableName: string;
    sectionName: string | null;
    userId: string;
    userName: string;
    startUtc: string;
    endUtc: string;
    note: string | null;
    status: ReservationStatus;
    requestedAtUtc: string;
    decidedAtUtc: string | null;
    decidedByName: string | null;
    decisionNote: string | null;
}

export interface TableReservationRequest {
    tableId: string;
    startUtc: string;
    endUtc: string;
    note: string | null;
}

/** A reservation lasts at most this long (mirrors ReservationBase.MaxDuration on the server). */
export const MAX_RESERVATION_HOURS = 4;
/** ...and at least this long (ReservationBase.MinDuration). */
export const MIN_RESERVATION_MINUTES = 30;
/** How far ahead a reservation may start (ReservationBase.MaxAdvance). */
export const MAX_ADVANCE_DAYS = 30;

export const tableHooks = createCrudHooks<StudyTable, StudyTableRequest>('tables');

const reservationsKey = ['table-reservations'] as const;

/** Students get their own reservations; librarians and administrators get everyone's. */
export function useReservations() {
    return useQuery({
        queryKey: reservationsKey,
        queryFn: async () => (await api.get<TableReservation[]>('/table-reservations')).data,
        refetchInterval: 60 * 1000,
    });
}

/** A taken slot on a table: Approved holds it, Pending is requested but undecided. Carries no user details. */
export interface TableBusySlot {
    tableId: string;
    startUtc: string;
    endUtc: string;
    status: ReservationStatus;
}

/** Slots taken on `date` (a local yyyy-MM-dd), refreshed every 30 seconds so the view stays live. */
export function useTableAvailability(date: string) {
    return useQuery({
        queryKey: [...reservationsKey, 'availability', date],
        queryFn: async () => {
            const from = new Date(`${date}T00:00`);
            const to = new Date(from);
            to.setDate(to.getDate() + 1);
            const response = await api.get<TableBusySlot[]>('/table-reservations/availability', {
                params: { from: from.toISOString(), to: to.toISOString() },
            });
            return response.data;
        },
        refetchInterval: 30 * 1000,
    });
}

/** The most days one availability request may cover (mirrors MaxAvailabilityWindow on the server). */
const AVAILABILITY_WINDOW_DAYS = 7;

/**
 * What `url` says is taken on each of `days` (consecutive local yyyy-MM-dd), by day. A day is missing until its week has
 * loaded. Refreshed every 30 seconds, like the single day.
 */
export function useAvailabilityDays<T extends { startUtc: string; endUtc: string }>(key: readonly string[], url: string, days: string[]) {
    const weeks: string[][] = [];
    for (let i = 0; i < days.length; i += AVAILABILITY_WINDOW_DAYS) weeks.push(days.slice(i, i + AVAILABILITY_WINDOW_DAYS));

    const results = useQueries({
        queries: weeks.map(week => ({
            queryKey: [...key, 'availability', week[0], week.length],
            queryFn: async () => {
                const from = new Date(`${week[0]}T00:00`);
                const to = new Date(`${week[week.length - 1]}T00:00`);
                to.setDate(to.getDate() + 1);
                const response = await api.get<T[]>(url, { params: { from: from.toISOString(), to: to.toISOString() } });
                return response.data;
            },
            refetchInterval: 30 * 1000,
        })),
    });

    const byDay = new Map<string, T[]>();
    weeks.forEach((week, index) => {
        const slots = results[index].data;
        if (!slots) return;
        for (const day of week) {
            const start = new Date(`${day}T00:00`);
            const end = new Date(start);
            end.setDate(end.getDate() + 1);
            byDay.set(day, slots.filter(slot => new Date(slot.startUtc) < end && new Date(slot.endUtc) > start));
        }
    });
    return { byDay, isError: results.some(result => result.isError) };
}

export const useTableAvailabilityDays = (days: string[]) =>
    useAvailabilityDays<TableBusySlot>(reservationsKey, '/table-reservations/availability', days);

/** The first of `slots` (one table's or one room's) with the given status that overlaps the local `from`–`to` range on `date`, if any. */
export function findOverlap<T extends { startUtc: string; endUtc: string; status: ReservationStatus }>(
    slots: T[],
    status: ReservationStatus,
    date: string,
    from: string,
    to: string,
) {
    const start = new Date(`${date}T${from}`).getTime();
    const end = new Date(`${date}T${to}`).getTime();
    if (!(end > start)) return undefined;
    return slots.find(
        slot => slot.status === status && new Date(slot.startUtc).getTime() < end && new Date(slot.endUtc).getTime() > start,
    );
}

/**
 * Table and room reservations hold each other's time (a reserved room takes its tables), so a change to either must
 * refresh both lists and both availability views.
 */
export const roomReservationsKey = ['room-reservations'] as const;

export function useReservationMutation<TData, TVars>(fn: (vars: TVars) => Promise<TData>) {
    const queryClient = useQueryClient();
    return useMutation<TData, Error, TVars>({
        mutationFn: fn,
        onSuccess: () =>
            Promise.all([
                queryClient.invalidateQueries({ queryKey: reservationsKey }),
                queryClient.invalidateQueries({ queryKey: roomReservationsKey }),
                queryClient.invalidateQueries({ queryKey: bookingsKey }),
            ]),
    });
}

/**
 * Files a request. `idempotencyKey` makes a retry or double submit of the same request return the reservation already
 * filed instead of creating another; reuse the key for retries and use a fresh one for a different request.
 */
export const useRequestReservation = () =>
    useReservationMutation(
        async ({ idempotencyKey, ...body }: TableReservationRequest & { idempotencyKey: string }) =>
            (await api.post<TableReservation>('/table-reservations', body, { headers: { 'Idempotency-Key': idempotencyKey } })).data,
    );

export const useApproveReservation = () =>
    useReservationMutation(async (id: string) => (await api.post<TableReservation>(`/table-reservations/${id}/approve`)).data);

export const useRejectReservation = () =>
    useReservationMutation(
        async ({ id, reason }: { id: string; reason: string | null }) =>
            (await api.post<TableReservation>(`/table-reservations/${id}/reject`, { reason })).data,
    );

export const useCancelReservation = () =>
    useReservationMutation(async (id: string) => (await api.post<TableReservation>(`/table-reservations/${id}/cancel`)).data);

const formatter = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' });
const timeFormatter = new Intl.DateTimeFormat(undefined, { timeStyle: 'short' });

/** "Nov 8, 2026, 2:00 PM – 4:00 PM" in the viewer's own time zone. */
export function formatReservationTime(startUtc: string, endUtc: string) {
    return `${formatter.format(new Date(startUtc))} – ${timeFormatter.format(new Date(endUtc))}`;
}
