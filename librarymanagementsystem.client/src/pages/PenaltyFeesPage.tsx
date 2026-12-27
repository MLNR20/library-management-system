import { useMemo, useState } from 'react';
import type { FormEvent } from 'react';
import { z } from 'zod';
import {
    PenaltyFeeStatus,
    useCreatePenaltyFee,
    useDeletePenaltyFee,
    useFeeBorrowers,
    usePenaltyFees,
    useResolvePenaltyFee,
    useUpdatePenaltyFee,
} from '../api/penalties.ts';
import type { PenaltyFee } from '../api/penalties.ts';
import { bookHooks } from '../api/resources.ts';
import { DataTable } from '../components/data-table/DataTable.tsx';
import { createDataTableColumnHelper } from '../components/data-table/tableConfig.ts';
import type { DataTableColumn } from '../components/data-table/tableConfig.ts';
import { FormBuilder } from '../components/form/FormBuilder.tsx';
import type { FormField } from '../components/form/FormBuilder.tsx';
import { Page } from '../components/layout/Page.tsx';
import { feeColumns, feeStatusFilter } from '../components/penalties/penaltyColumns.tsx';
import { ConfirmDialog } from '../components/ui/ConfirmDialog.tsx';
import { CheckCircleIcon, EditIcon, TrashIcon } from '../components/ui/icons.tsx';
import { Modal } from '../components/ui/Modal.tsx';
import { getErrorMessage } from '../lib/api.ts';

const filters = [feeStatusFilter];

const amount = z.number({ error: 'Enter the amount' }).min(0.01, 'Enter an amount above zero').max(1000000, 'That amount is too large');
const remarksSchema = z.string().max(500, 'Remarks must be at most 500 characters');
const createSchema = z.object({
    userId: z.string().min(1, 'Select a borrower'),
    bookId: z.string().min(1, 'Select a book'),
    amount,
    remarks: remarksSchema,
});
const editSchema = z.object({ amount, remarks: remarksSchema });

const editFields: FormField<z.input<typeof editSchema>>[] = [
    { name: 'amount', label: 'Amount', type: 'number', min: 0.01, step: 0.01, span: 2 },
    { name: 'remarks', label: 'Remarks (optional)', type: 'textarea', rows: 3 },
];

type Dialog = { kind: 'create' } | { kind: 'edit' | 'delete' | 'resolve'; fee: PenaltyFee };

/** Librarians and administrators record, correct and clear what readers owe for books. */
export function PenaltyFeesPage() {
    const fees = usePenaltyFees();
    const borrowers = useFeeBorrowers();
    const books = bookHooks.useList();
    const create = useCreatePenaltyFee();
    const update = useUpdatePenaltyFee();
    const remove = useDeletePenaltyFee();
    const resolve = useResolvePenaltyFee();
    const [dialog, setDialog] = useState<Dialog | null>(null);
    const [remarks, setRemarks] = useState('');

    const createFields = useMemo<FormField<z.input<typeof createSchema>>[]>(
        () => [
            {
                name: 'userId',
                label: 'Borrower',
                type: 'select',
                placeholder: 'Select a borrower',
                span: 2,
                options: (borrowers.data ?? []).map(b => ({
                    value: b.id,
                    label: b.fullName ? `${b.fullName} (${b.userName})` : b.userName,
                })),
            },
            {
                name: 'bookId',
                label: 'Book',
                type: 'select',
                placeholder: 'Select a book',
                span: 2,
                options: (books.data ?? []).map(b => ({ value: b.id, label: `${b.title} (${b.isbn})` })),
            },
            ...(editFields as FormField<z.input<typeof createSchema>>[]),
        ],
        [borrowers.data, books.data],
    );

    const columns = useMemo(() => {
        const helper = createDataTableColumnHelper<PenaltyFee>();
        const borrower = helper.accessor('userName', { header: 'Borrower' });
        const actions = helper.display({
            id: 'actions',
            header: () => <span className="sr-only">Actions</span>,
            cell: ({ row }) => {
                const fee = row.original;
                const name = `${fee.userName}'s fee for ${fee.bookTitle}`;
                return (
                    // A cleared fee is a record of a settlement: nothing about it can be changed.
                    fee.status === PenaltyFeeStatus.Cleared ? (
                        <span className="text-xs opacity-60">Cleared by {fee.clearedByName}</span>
                    ) : (
                        <div className="flex justify-end gap-1">
                            <button
                                className="btn btn-ghost btn-sm btn-square text-success"
                                aria-label={`Resolve ${name}`}
                                title="Resolve"
                                onClick={() => setDialog({ kind: 'resolve', fee })}
                            >
                                <CheckCircleIcon className="h-4 w-4" />
                            </button>
                            <button
                                className="btn btn-ghost btn-sm btn-square"
                                aria-label={`Edit ${name}`}
                                title="Edit"
                                onClick={() => setDialog({ kind: 'edit', fee })}
                            >
                                <EditIcon className="h-4 w-4" />
                            </button>
                            <button
                                className="btn btn-ghost btn-sm btn-square text-error"
                                aria-label={`Delete ${name}`}
                                title="Delete"
                                onClick={() => setDialog({ kind: 'delete', fee })}
                            >
                                <TrashIcon className="h-4 w-4" />
                            </button>
                        </div>
                    )
                );
            },
        });
        return [borrower, ...feeColumns, actions] as DataTableColumn<PenaltyFee>[];
    }, []);

    const close = () => {
        setDialog(null);
        setRemarks('');
        create.reset();
        update.reset();
        remove.reset();
        resolve.reset();
    };

    const selected = dialog && dialog.kind !== 'create' ? dialog.fee : null;

    const submitResolve = (event: FormEvent) => {
        event.preventDefault();
        if (!selected) return;
        resolve.mutate({ id: selected.id, remarks: remarks.trim() || null }, { onSuccess: close });
    };

    return (
        <Page
            title="Penalty fees"
            description="What readers owe for books. A reader cannot reserve or borrow until theirs are cleared."
            actions={
                <button type="button" className="btn btn-primary" onClick={() => setDialog({ kind: 'create' })}>
                    Create Penalty Fee
                </button>
            }
        >
            {fees.isError ? (
                <div role="alert" className="alert alert-error alert-soft">
                    Could not load the penalty fees: {getErrorMessage(fees.error)}
                </div>
            ) : (
                <DataTable
                    data={fees.data}
                    columns={columns}
                    filters={filters}
                    searchPlaceholder="Search borrower or book..."
                    isLoading={fees.isLoading}
                    emptyMessage="No penalty fees."
                />
            )}

            <Modal open={dialog?.kind === 'create'} title="Create Penalty Fee" onClose={close}>
                <FormBuilder
                    schema={createSchema}
                    fields={createFields}
                    defaultValues={{ userId: '', bookId: '', remarks: '' }}
                    submitLabel="Create"
                    onCancel={close}
                    onSubmit={values => create.mutate({ ...values, remarks: values.remarks.trim() || null }, { onSuccess: close })}
                    formError={create.error ? getErrorMessage(create.error) : undefined}
                />
            </Modal>

            <Modal open={dialog?.kind === 'edit'} title="Edit penalty fee" onClose={close} className="max-w-md">
                {selected && (
                    <>
                        <p className="mb-3 text-sm opacity-70">
                            {selected.userName} &middot; {selected.bookTitle}
                        </p>
                        <FormBuilder
                            schema={editSchema}
                            fields={editFields}
                            defaultValues={{ amount: selected.penaltyAmount, remarks: selected.remarks ?? '' }}
                            submitLabel="Save changes"
                            onCancel={close}
                            onSubmit={values =>
                                update.mutate(
                                    { id: selected.id, amount: values.amount, remarks: values.remarks.trim() || null },
                                    { onSuccess: close },
                                )
                            }
                            formError={update.error ? getErrorMessage(update.error) : undefined}
                        />
                    </>
                )}
            </Modal>

            <ConfirmDialog
                open={dialog?.kind === 'delete'}
                title="Delete penalty fee"
                message={
                    selected
                        ? `Delete the fee of ${selected.penaltyAmount.toFixed(2)} for ${selected.userName} (${selected.bookTitle})? This cannot be undone.`
                        : ''
                }
                isPending={remove.isPending}
                error={remove.error ? getErrorMessage(remove.error) : undefined}
                onConfirm={() => selected && remove.mutate(selected.id, { onSuccess: close })}
                onCancel={close}
            />

            <Modal open={dialog?.kind === 'resolve'} title="Resolve penalty fee" onClose={close} className="max-w-md">
                <form className="flex flex-col gap-4" onSubmit={submitResolve}>
                    <p>
                        Record that {selected?.userName} has settled the fee of {selected?.penaltyAmount.toFixed(2)} for &lsquo;
                        {selected?.bookTitle}&rsquo;.
                    </p>
                    <label className="flex flex-col gap-1">
                        <span className="text-sm">Remarks (optional)</span>
                        <textarea className="textarea w-full" rows={3} maxLength={500} value={remarks} onChange={e => setRemarks(e.target.value)} />
                    </label>
                    {resolve.error && (
                        <div role="alert" className="alert alert-error alert-soft">
                            {getErrorMessage(resolve.error)}
                        </div>
                    )}
                    <div className="flex justify-end gap-2">
                        <button type="button" className="btn btn-ghost" onClick={close} disabled={resolve.isPending}>
                            Cancel
                        </button>
                        <button className="btn btn-success" disabled={resolve.isPending}>
                            Mark as cleared
                        </button>
                    </div>
                </form>
            </Modal>
        </Page>
    );
}
