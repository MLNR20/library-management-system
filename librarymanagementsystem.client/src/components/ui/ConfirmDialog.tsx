import type { ReactNode } from 'react';
import { Modal } from './Modal.tsx';

interface ConfirmDialogProps {
    open: boolean;
    title: string;
    message: ReactNode;
    confirmLabel?: string;
    isPending?: boolean;
    error?: string;
    /** Why the action can never succeed. Replaces the question and leaves only a Close button. */
    blocked?: { title: string; reason: string };
    onConfirm: () => void;
    onCancel: () => void;
}

export function ConfirmDialog({
    open,
    title,
    message,
    confirmLabel = 'Delete',
    isPending = false,
    error,
    blocked,
    onConfirm,
    onCancel,
}: ConfirmDialogProps) {
    return (
        <Modal open={open} title={blocked?.title ?? title} onClose={onCancel} className="max-w-md">
            {blocked ? (
                <div className="flex flex-col gap-4">
                    <div role="alert" className="alert alert-warning alert-soft">
                        {blocked.reason}
                    </div>
                    <div className="flex justify-end">
                        <button type="button" className="btn btn-primary" onClick={onCancel}>
                            Close
                        </button>
                    </div>
                </div>
            ) : (
            <div className="flex flex-col gap-4">
                <p>{message}</p>
                {error && (
                    <div role="alert" className="alert alert-error alert-soft">
                        {error}
                    </div>
                )}
                <div className="flex justify-end gap-2">
                    <button className="btn btn-ghost" onClick={onCancel} disabled={isPending}>
                        Cancel
                    </button>
                    <button className="btn btn-error" onClick={onConfirm} disabled={isPending}>
                        {isPending && <span className="loading loading-spinner loading-sm" />}
                        {confirmLabel}
                    </button>
                </div>
            </div>
            )}
        </Modal>
    );
}
