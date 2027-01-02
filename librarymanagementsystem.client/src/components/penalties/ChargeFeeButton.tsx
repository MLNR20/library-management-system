import { useState } from 'react';
import type { FormEvent } from 'react';
import { useChargeLoan, useReturnFound } from '../../api/penalties.ts';
import { getErrorMessage } from '../../lib/api.ts';
import { Modal } from '../ui/Modal.tsx';

interface Props {
    borrowingId: string;
    bookTitle: string;
    borrowerName: string;
}

/** Closes the loan of a lost or damaged book: charge the borrower for it, or record that it came back fine. */
export function ChargeFeeButton({ borrowingId, bookTitle, borrowerName }: Props) {
    const charge = useChargeLoan();
    const found = useReturnFound();
    const [outcome, setOutcome] = useState<'charge' | 'returned'>('charge');
    const [open, setOpen] = useState(false);
    const [amount, setAmount] = useState('');
    const [remarks, setRemarks] = useState('');

    const close = () => {
        setOpen(false);
        setOutcome('charge');
        setAmount('');
        setRemarks('');
        charge.reset();
        found.reset();
    };

    const returned = outcome === 'returned';
    const error = returned ? found.error : charge.error;
    const isPending = charge.isPending || found.isPending;

    const submit = (event: FormEvent) => {
        event.preventDefault();
        if (returned) {
            found.mutate(borrowingId, { onSuccess: close });
            return;
        }

        charge.mutate({ borrowingId, amount: Number(amount), remarks: remarks.trim() || null }, { onSuccess: close });
    };

    return (
        <>
            <button type="button" className="btn btn-warning btn-sm" onClick={() => setOpen(true)}>
                Close loan
            </button>
            <Modal open={open} title="Close a lost or damaged loan" onClose={close} className="max-w-md">
                <form className="flex flex-col gap-4 text-left whitespace-normal" onSubmit={submit}>
                    <label className="flex flex-col gap-1">
                        <span className="text-sm">What happened</span>
                        <select
                            className="select w-full"
                            value={outcome}
                            onChange={e => setOutcome(e.target.value as 'charge' | 'returned')}
                        >
                            <option value="charge">Lost or damaged: charge the borrower</option>
                            <option value="returned">Returned in good condition</option>
                        </select>
                    </label>
                    {returned ? (
                        <p>
                            This records that {borrowerName} brought back &lsquo;{bookTitle}&rsquo; and makes it available again.
                            Nothing is charged for the book. Any late penalty still applies.
                        </p>
                    ) : (
                        <>
                        <p>
                            This closes {borrowerName}&rsquo;s loan of &lsquo;{bookTitle}&rsquo; and stops the overdue penalty. Any overdue
                            penalty built up so far is added to the amount.
                        </p>
                        <label className="flex flex-col gap-1">
                            <span className="text-sm">Cost of the loss or damage</span>
                            <input
                                type="number"
                                className="input w-full"
                                min="0.01"
                                max="1000000"
                                step="0.01"
                                required
                                value={amount}
                                onChange={e => setAmount(e.target.value)}
                            />
                        </label>
                        <label className="flex flex-col gap-1">
                            <span className="text-sm">Remarks (optional)</span>
                            <textarea className="textarea w-full" rows={3} maxLength={500} value={remarks} onChange={e => setRemarks(e.target.value)} />
                        </label>
                        </>
                    )}
                    {error && (
                        <div role="alert" className="alert alert-error alert-soft">
                            {getErrorMessage(error)}
                        </div>
                    )}
                    <div className="flex justify-end gap-2">
                        <button type="button" className="btn btn-ghost" onClick={close} disabled={isPending}>
                            Cancel
                        </button>
                        <button className={`btn ${returned ? 'btn-success' : 'btn-warning'}`} disabled={isPending}>
                            {returned ? 'Mark as returned' : 'Charge and close loan'}
                        </button>
                    </div>
                </form>
            </Modal>
        </>
    );
}
