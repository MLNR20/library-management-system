import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../lib/api.ts';

// Mirrors Dtos/Penalties in LibraryManagementSystem.Server.

/** Numeric values match the server's PenaltyFeeStatus enum. */
export const PenaltyFeeStatus = {
    Unpaid: 0,
    Cleared: 1,
} as const;
export type PenaltyFeeStatus = (typeof PenaltyFeeStatus)[keyof typeof PenaltyFeeStatus];

export interface PenaltyFee {
    id: string;
    userId: string;
    userName: string;
    bookId: string;
    bookTitle: string;
    penaltyAmount: number;
    status: PenaltyFeeStatus;
    dateIssuedUtc: string;
    clearedByName: string | null;
    clearedDateUtc: string | null;
    remarks: string | null;
}

/** The staff table and the readers' tables, a page at a time. `mine` is as for usePenaltyFees. */
export const penaltyFeePages = (mine = false) => ({
    queryKey: ['penalty-fees'],
    url: '/penalty-fees/page',
    params: { mine },
    refetchInterval: 30 * 1000,
});

/** Students get their own fees; librarians and administrators get everyone's unless `mine` is set. */
export function usePenaltyFees(mine = false) {
    return useQuery({
        queryKey: ['penalty-fees', { mine }],
        queryFn: async () => (await api.get<PenaltyFee[]>('/penalty-fees', { params: { mine } })).data,
        refetchInterval: 30 * 1000,
    });
}

/** Charging and clearing change loans, reservations and what a reader may do, so everything is refreshed. */
function usePenaltyMutation<TVars>(fn: (vars: TVars) => Promise<unknown>) {
    const queryClient = useQueryClient();
    return useMutation<unknown, Error, TVars>({
        mutationFn: fn,
        onSettled: () => queryClient.invalidateQueries(),
    });
}

/** Closes the loan of a lost or damaged book and issues the borrower a fee. Staff only. */
export const useChargeLoan = () =>
    usePenaltyMutation(async ({ borrowingId, ...body }: { borrowingId: string; amount: number; remarks: string | null }) =>
        api.post(`/borrowings/${borrowingId}/charge`, body),
    );

/** A book marked lost or damaged came back in good condition: closes the loan with no fee. Staff only. */
export const useReturnFound = () =>
    usePenaltyMutation(async (borrowingId: string) => api.post(`/borrowings/${borrowingId}/found`));

/** Someone a fee can be entered against. */
export interface FeeBorrower {
    id: string;
    userName: string;
    fullName: string;
}

/** Students and visitors. Staff only. */
export function useFeeBorrowers() {
    return useQuery({
        queryKey: ['penalty-fees', 'borrowers'],
        queryFn: async () => (await api.get<FeeBorrower[]>('/penalty-fees/borrowers')).data,
    });
}

export const useCreatePenaltyFee = () =>
    usePenaltyMutation(async (body: { userId: string; bookId: string; amount: number; remarks: string | null }) =>
        api.post('/penalty-fees', body),
    );

export const useUpdatePenaltyFee = () =>
    usePenaltyMutation(async ({ id, ...body }: { id: string; amount: number; remarks: string | null }) =>
        api.put(`/penalty-fees/${id}`, body),
    );

export const useDeletePenaltyFee = () => usePenaltyMutation(async (id: string) => api.delete(`/penalty-fees/${id}`));

/** Marks a fee cleared. Staff only. */
export const useResolvePenaltyFee = () =>
    usePenaltyMutation(async ({ id, remarks }: { id: string; remarks: string | null }) =>
        api.post(`/penalty-fees/${id}/resolve`, { remarks }),
    );
