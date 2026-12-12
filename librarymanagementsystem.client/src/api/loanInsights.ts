import { useQuery } from '@tanstack/react-query';
import { api } from '../lib/api.ts';
import type { Borrowing } from './borrowings.ts';

// Mirrors Dtos/Borrowings/LoanInsightDtos on the server. Staff only.

export interface DailyLoanCount {
    /** A calendar day, yyyy-MM-dd, in this browser's time zone. */
    date: string;
    count: number;
}

export interface DueLoans {
    /** How many days ahead "due soon" looks. */
    dueSoonDays: number;
    overdue: Borrowing[];
    dueSoon: Borrowing[];
}

export interface DueCounts {
    dueSoonDays: number;
    overdue: number;
    dueSoon: number;
}

export const dailyLoansKey = ['daily-loans'] as const;
export const dueLoansKey = ['due-loans'] as const;

/** Books lent on each of the last `days` days, oldest first. */
export function useDailyLoans(days: number) {
    return useQuery({
        queryKey: [...dailyLoansKey, days],
        queryFn: async () =>
            (
                await api.get<DailyLoanCount[]>('/borrowings/daily', {
                    // getTimezoneOffset counts minutes behind UTC; the server wants minutes ahead.
                    params: { days, utcOffsetMinutes: -new Date().getTimezoneOffset() },
                })
            ).data,
    });
}

/** Overdue loans and those due soon. Pass false for anyone who is not staff, so nothing is asked for. */
export function useDueLoans(enabled = true) {
    return useQuery({
        queryKey: dueLoansKey,
        queryFn: async () => (await api.get<DueLoans>('/borrowings/due')).data,
        enabled,
        refetchInterval: 60 * 1000,
    });
}

/** Only how many loans are overdue and due soon, for the cards and the sidebar. */
export function useDueCounts(enabled = true) {
    return useQuery({
        // Under dueLoansKey, so whatever refreshes the lists refreshes the counts.
        queryKey: [...dueLoansKey, 'counts'],
        queryFn: async () => (await api.get<DueCounts>('/borrowings/due/counts')).data,
        enabled,
        refetchInterval: 60 * 1000,
    });
}
