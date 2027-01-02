import { Link } from 'react-router';
import { Modal } from '../ui/Modal.tsx';

/** Shown when the server refuses a reservation or loan because the reader owes penalty fees. */
export function OutstandingFeesDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
    return (
        <Modal open={open} title="Clear your penalty fees first" onClose={onClose} className="max-w-md">
            <div className="flex flex-col gap-4">
                <p>
                    You have unpaid penalty fees. You cannot reserve or borrow books until a librarian has cleared all of them.
                </p>
                <div className="flex justify-end gap-2">
                    <button type="button" className="btn btn-ghost" onClick={onClose}>
                        Close
                    </button>
                    <Link to="/student/loans" className="btn btn-primary" onClick={onClose}>
                        See my penalty fees
                    </Link>
                </div>
            </div>
        </Modal>
    );
}
