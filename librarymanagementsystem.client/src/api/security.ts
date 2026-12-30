import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../lib/api.ts';

// Mirrors Dtos/Auth/TwoFactorDtos in LibraryManagementSystem.Server. Everyone only ever sees their own account.

export interface TrustedDevice {
    id: string;
    createdAtUtc: string;
    lastUsedAtUtc: string;
    expiresAtUtc: string;
    ipAddress: string | null;
    userAgent: string | null;
    /** The browser this request came from. */
    isCurrent: boolean;
}

export interface TwoFactorStatus {
    enabled: boolean;
    /** False for accounts that only sign in with Google. */
    hasPassword: boolean;
    recoveryCodesLeft: number;
    devices: TrustedDevice[];
}

export interface TwoFactorSetup {
    sharedKey: string;
    authenticatorUri: string;
}

export interface LoginHistoryEntry {
    id: string;
    timestampUtc: string;
    action: string;
    success: boolean;
    details: string | null;
    ipAddress: string | null;
    userAgent: string | null;
}

const twoFactorKey = ['two-factor'] as const;

export function useTwoFactor() {
    return useQuery({
        queryKey: twoFactorKey,
        queryFn: async () => (await api.get<TwoFactorStatus>('/two-factor')).data,
    });
}

export function useLoginHistory() {
    return useQuery({
        queryKey: ['login-history'],
        queryFn: async () => (await api.get<LoginHistoryEntry[]>('/sessions/history')).data,
    });
}

/** Each change alters what the status shows and adds a line to the history. */
function useTwoFactorMutation<TResult, TVars>(fn: (vars: TVars) => Promise<TResult>) {
    const queryClient = useQueryClient();
    return useMutation<TResult, Error, TVars>({
        mutationFn: fn,
        onSuccess: () => {
            queryClient.invalidateQueries({ queryKey: twoFactorKey });
            queryClient.invalidateQueries({ queryKey: ['login-history'] });
        },
    });
}

export const useStartTwoFactor = () =>
    useTwoFactorMutation(async (password: string | null) =>
        (await api.post<TwoFactorSetup>('/two-factor/setup', { password })).data,
    );

/** Resolves with the recovery codes, which the server shows only once. */
export const useEnableTwoFactor = () =>
    useTwoFactorMutation(async (code: string) =>
        (await api.post<{ recoveryCodes: string[] }>('/two-factor/enable', { code })).data.recoveryCodes,
    );

export const useDisableTwoFactor = () =>
    useTwoFactorMutation(async (code: string) => {
        await api.post('/two-factor/disable', { code });
    });

export const useNewRecoveryCodes = () =>
    useTwoFactorMutation(async (code: string) =>
        (await api.post<{ recoveryCodes: string[] }>('/two-factor/recovery-codes', { code })).data.recoveryCodes,
    );

export const useForgetDevice = () =>
    useTwoFactorMutation(async (id: string) => {
        await api.delete(`/two-factor/devices/${id}`);
    });
