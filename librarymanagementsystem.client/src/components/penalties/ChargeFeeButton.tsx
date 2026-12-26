import { useState } from 'react';
import type { FormEvent } from 'react';
import { useChargeLoan } from '../../api/penalties.ts';
import { getErrorMessage } from '../../lib/api.ts';
import { Modal } from '../ui/Modal.tsx';

interface Props {
    borrowingId: string;
    bookTitle: string;
    borrowerName: string;
}

/** Closes the loan of a lost or damaged book by charging the borrower for it. */
export function ChargeFeeButton({ borrowingId, bookTitle, borrowerName }: Props) {
    const charge = useChargeLoan();
    const [open, setOpen] = useState(false);
    const [amount, setAmount] = useState('');
    const [remarks, setRemarks] = useState('');

    const close = () => {
        setOpen(false);
        setAmount('');
        setRemarks('');
        charge.reset();
    };

    const submit = (event: FormEvent) => {
        event.preventDefault();
        charge.mutate({ borrowingId, amount: Number(amount), remarks: remarks.trim() || null }, { onSuccess: close });
    };

    return (
        <>
            <button type="button" className="btn btn-warning btn-sm" onClick={() => setOpen(true)}>
                Charge fee
            </button>
            <Modal open={open} title="Charge a penalty fee" onClose={close} className="max-w-md">
                <form className="flex flex-col gap-4 text-left whitespace-normal" onSubmit={submit}>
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
                    {charge.error && (
                        <div role="alert" className="alert alert-error alert-soft">
                            {getErrorMessage(charge.error)}
                        </div>
                    )}
                    <div className="flex justify-end gap-2">
                        <button type="button" className="btn btn-ghost" onClick={close} disabled={charge.isPending}>
                            Cancel
                        </button>
                        <button className="btn btn-warning" disabled={charge.isPending}>
                            Charge and close loan
                        </button>
                    </div>
                </form>
            </Modal>
        </>
    );
}
