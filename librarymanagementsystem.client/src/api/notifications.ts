import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../lib/api.ts';

// Mirrors Dtos/Notifications in LibraryManagementSystem.Server. Everyone only ever sees their own.

/** Numeric values match the server's NotificationKind enum. */
export const NotificationKind = {
    DueSoon: 0,
    Overdue: 1,
    SubscriptionExpiring: 2,
} as const;
export type NotificationKind = (typeof NotificationKind)[keyof typeof NotificationKind];

export interface AppNotification {
    id: string;
    /** Set for loan reminders (DueSoon, Overdue). */
    borrowingId: string | null;
    /** Set for subscription warnings (SubscriptionExpiring). */
    subscriptionId: string | null;
    kind: NotificationKind;
    message: string;
    createdAtUtc: string;
    isRead: boolean;
}

const notificationsKey = ['notifications'] as const;

/** The reminder job writes once a day, so a slow poll is plenty. */
export function useNotifications() {
    return useQuery({
        queryKey: notificationsKey,
        queryFn: async () => (await api.get<AppNotification[]>('/notifications')).data,
        refetchInterval: 5 * 60 * 1000,
    });
}

export function useMarkNotificationRead() {
    const queryClient = useQueryClient();
    return useMutation<void, Error, string>({
        mutationFn: async id => {
            await api.post(`/notifications/${id}/read`);
        },
        onSettled: () => queryClient.invalidateQueries({ queryKey: notificationsKey }),
    });
}

export function useMarkAllNotificationsRead() {
    const queryClient = useQueryClient();
    return useMutation<void, Error, void>({
        mutationFn: async () => {
            await api.post('/notifications/read-all');
        },
        onSettled: () => queryClient.invalidateQueries({ queryKey: notificationsKey }),
    });
}
