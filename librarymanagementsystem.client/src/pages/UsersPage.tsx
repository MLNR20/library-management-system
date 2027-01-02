import { useState } from 'react';
import { z } from 'zod';
import { DataTable } from '../components/data-table/DataTable.tsx';
import { createDataTableColumnHelper } from '../components/data-table/tableConfig.ts';
import type { DataTableFilter } from '../components/data-table/tableConfig.ts';
import { FormBuilder } from '../components/form/FormBuilder.tsx';
import type { FormField } from '../components/form/FormBuilder.tsx';
import { Page } from '../components/layout/Page.tsx';
import { ConfirmDialog } from '../components/ui/ConfirmDialog.tsx';
import { Modal } from '../components/ui/Modal.tsx';
import { useToast } from '../components/ui/toastContext.ts';
import { ADMIN_ROLE, roleHooks, useSetUserActive, useSetUserRoles } from '../api/admin.ts';
import type { UserWithRoles } from '../api/admin.ts';
import { useAuth } from '../auth/useAuth.ts';
import { getErrorMessage } from '../lib/api.ts';

const rolesSchema = z.object({ roleNames: z.array(z.string()) });

const usersSource = { queryKey: ['users'], url: '/users/page' };

export function UsersPage() {
    const { user: me } = useAuth();
    const roles = roleHooks.useList();
    const setRoles = useSetUserRoles();
    const setActive = useSetUserActive();
    const toast = useToast();

    const [editing, setEditing] = useState<UserWithRoles | null>(null);
    const [formError, setFormError] = useState<string>();
    const [deactivating, setDeactivating] = useState<UserWithRoles | null>(null);

    // The column set closes over state setters only, which are stable.
    const [columns] = useState(() => {
        const helper = createDataTableColumnHelper<UserWithRoles>();
        return helper.columns([
            helper.accessor(row => row.user.userName, { id: 'userName', header: 'User name' }),
            helper.accessor(row => row.user.email, { id: 'email', header: 'Email' }),
            helper.accessor(row => row.roles.join(', '), {
                id: 'roles',
                header: 'Roles',
                cell: info => {
                    const names = info.row.original.roles;
                    if (names.length === 0) return <span className="opacity-40">No roles</span>;
                    return (
                        <div className="flex flex-wrap gap-1">
                            {names.map(name => (
                                <span
                                    key={name}
                                    className={`badge badge-soft badge-sm ${name === ADMIN_ROLE ? 'badge-primary' : ''}`}
                                >
                                    {name}
                                </span>
                            ))}
                        </div>
                    );
                },
            }),
            helper.accessor(row => (row.user.isActive ? 'Active' : 'Deactivated'), {
                id: 'status',
                header: 'Status',
                cell: info => (
                    <span className={`badge badge-soft badge-sm ${info.row.original.user.isActive ? 'badge-success' : 'badge-error'}`}>
                        {info.getValue()}
                    </span>
                ),
            }),
            helper.display({
                id: 'actions',
                header: () => <span className="sr-only">Actions</span>,
                cell: ({ row }) => (
                    <div className="flex justify-end gap-1">
                        <button
                            className="btn btn-ghost btn-xs"
                            onClick={() => {
                                setFormError(undefined);
                                setEditing(row.original);
                            }}
                        >
                            Manage roles
                        </button>
                        <StatusButton account={row.original} onDeactivate={setDeactivating} />
                    </div>
                ),
            }),
        ]);
    });

    const roleField: FormField<z.input<typeof rolesSchema>>[] = [
        {
            name: 'roleNames',
            label: 'Roles',
            type: 'checkboxGroup',
            span: 2,
            options: (roles.data ?? []).map(role => ({ label: role.name, value: role.name })),
        },
    ];

    const filters: DataTableFilter[] = [
        { id: 'role', label: 'Roles', options: (roles.data ?? []).map(role => ({ label: role.name, value: role.name })) },
        {
            id: 'active',
            label: 'Statuses',
            options: [
                { value: 'true', label: 'Active' },
                { value: 'false', label: 'Deactivated' },
            ],
        },
    ];

    async function handleSubmit(values: z.output<typeof rolesSchema>) {
        if (!editing) return;
        setFormError(undefined);
        try {
            await setRoles.mutateAsync({ userId: editing.user.id, roleNames: values.roleNames });
            setEditing(null);
        } catch (error) {
            setFormError(getErrorMessage(error));
        }
    }

    function handleDeactivate() {
        if (!deactivating) return;
        setActive.mutate(
            { userId: deactivating.user.id, isActive: false },
            {
                onSuccess: () => {
                    toast.success(`${deactivating.user.userName} was deactivated.`);
                    setDeactivating(null);
                },
            },
        );
    }

    return (
        <Page
            title="Users"
            description="Everyone who can sign in, and the roles they hold. Role changes apply straight away, though their menus can take a few minutes to catch up."
        >
            <DataTable
                source={usersSource}
                columns={columns}
                filters={filters}
                searchPlaceholder="Search users..."
                emptyMessage="No users yet."
                label="users"
            />

            <Modal open={editing !== null} title={`Roles for ${editing?.user.userName ?? ''}`} onClose={() => setEditing(null)}>
                {editing && (
                    <div className="flex flex-col gap-4">
                        {editing.user.id === me?.id && (
                            <div role="note" className="alert alert-warning alert-soft">
                                This is your own account.
                            </div>
                        )}
                        <FormBuilder
                            schema={rolesSchema}
                            fields={roleField}
                            defaultValues={{ roleNames: editing.roles }}
                            submitLabel="Save roles"
                            onCancel={() => setEditing(null)}
                            onSubmit={handleSubmit}
                            formError={formError}
                        />
                    </div>
                )}
            </Modal>

            <ConfirmDialog
                open={deactivating !== null}
                title="Deactivate account"
                message={`Deactivate "${deactivating?.user.userName ?? ''}"? They keep their history but cannot borrow or reserve, and any Google sign-in they use is removed from Firebase. You can activate the account again.`}
                confirmLabel="Deactivate"
                isPending={setActive.isPending}
                error={setActive.error ? getErrorMessage(setActive.error) : undefined}
                onConfirm={handleDeactivate}
                onCancel={() => {
                    setActive.reset();
                    setDeactivating(null);
                }}
            />
        </Page>
    );
}

/** Deactivate or Activate, whichever applies. Nobody is offered to deactivate their own account. */
function StatusButton({ account, onDeactivate }: { account: UserWithRoles; onDeactivate: (account: UserWithRoles) => void }) {
    const { user: me } = useAuth();
    const activate = useSetUserActive();
    const toast = useToast();
    const { id, userName, isActive } = account.user;

    if (!isActive) {
        return (
            <button
                className="btn btn-ghost btn-xs text-success"
                disabled={activate.isPending}
                onClick={() =>
                    activate.mutate(
                        { userId: id, isActive: true },
                        {
                            onSuccess: () => toast.success(`${userName} was activated.`),
                            onError: error => toast.error(getErrorMessage(error)),
                        },
                    )
                }
            >
                Activate
            </button>
        );
    }

    // The colour is left off a disabled button, or it would still look clickable.
    return (
        <button
            className={`btn btn-ghost btn-xs ${id === me?.id ? '' : 'text-error'}`}
            disabled={id === me?.id}
            title={id === me?.id ? 'You cannot deactivate your own account' : undefined}
            onClick={() => onDeactivate(account)}
        >
            Deactivate
        </button>
    );
}
