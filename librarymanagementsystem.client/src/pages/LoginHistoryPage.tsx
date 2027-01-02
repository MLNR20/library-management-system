import type { LoginHistoryEntry } from '../api/security.ts';
import { describeDevice } from '../api/sessions.ts';
import { DataTable } from '../components/data-table/DataTable.tsx';
import { createDataTableColumnHelper } from '../components/data-table/tableConfig.ts';
import { Page } from '../components/layout/Page.tsx';

const formatter = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' });

const actionLabels: Record<string, string> = {
    'Auth.Login': 'Signed in',
    'Auth.LoginFailed': 'Sign-in refused',
    'Auth.Logout': 'Signed out',
    'Auth.Register': 'Account created',
    'Auth.PasswordReset': 'Password changed',
    'Auth.TwoFactorEnabled': 'Two-step sign-in turned on',
    'Auth.TwoFactorDisabled': 'Two-step sign-in turned off',
    'Auth.RecoveryCodesReplaced': 'New recovery codes',
    'Auth.DeviceTrusted': 'Device remembered',
    'Auth.DeviceRemoved': 'Device forgotten',
    'Auth.RefreshReuse': 'Sign-in ended for safety',
    'Session.Revoked': 'Device signed out',
};

const helper = createDataTableColumnHelper<LoginHistoryEntry>();

// Kept at module scope so the table gets stable columns.
const columns = helper.columns([
    helper.accessor('timestampUtc', { header: 'When', cell: info => formatter.format(new Date(info.getValue())) }),
    helper.accessor(entry => actionLabels[entry.action] ?? entry.action, { id: 'action', header: 'What happened' }),
    helper.accessor(entry => (entry.success ? 'Successful' : 'Failed'), {
        id: 'result',
        header: 'Result',
        cell: info => (
            <span className={`badge ${info.getValue() === 'Successful' ? 'badge-success' : 'badge-error'}`}>{info.getValue()}</span>
        ),
    }),
    helper.accessor(entry => describeDevice(entry.userAgent), { id: 'device', header: 'Device' }),
    helper.accessor(entry => entry.ipAddress ?? '', { id: 'address', header: 'Address', cell: info => info.getValue() || '—' }),
    helper.accessor(entry => entry.details ?? '', { id: 'details', header: 'Details', cell: info => info.getValue() || '—' }),
]);

const filters = [
    {
        id: 'success',
        label: 'Results',
        options: [
            { value: 'true', label: 'Successful' },
            { value: 'false', label: 'Failed' },
        ],
    },
    {
        id: 'action',
        label: 'Events',
        options: Object.entries(actionLabels).map(([value, label]) => ({ value, label })),
    },
];

const source = { queryKey: ['login-history'], url: '/sessions/history/page' };

/** The signed-in user's own sign-ins and refused attempts. */
export function LoginHistoryPage() {
    return (
        <Page
            title="Login history"
            description="Your recent sign-ins, including attempts that were refused. If one was not you, change your password."
        >
            <DataTable
                source={source}
                columns={columns}
                filters={filters}
                searchPlaceholder="Search history..."
                emptyMessage="No sign-ins recorded yet."
                label="your login history"
            />
        </Page>
    );
}
