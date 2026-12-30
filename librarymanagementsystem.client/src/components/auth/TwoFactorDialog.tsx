import { useState } from 'react';
import type { TwoFactorRequiredError } from '../../auth/twoFactor.ts';
import { TwoFactorRequiredError as CodeNeeded } from '../../auth/twoFactor.ts';
import type { AuthSession } from '../../lib/authStorage.ts';
import { getErrorMessage } from '../../lib/api.ts';
import { Modal } from '../ui/Modal.tsx';

interface TwoFactorDialogProps {
    /** The sign-in waiting for its code; undefined while there is none. */
    challenge: TwoFactorRequiredError | undefined;
    onClose: () => void;
    onSignedIn: (session: AuthSession) => void;
}

/** The second step of a sign-in on a device the account does not know yet. */
export function TwoFactorDialog({ challenge, onClose, onSignedIn }: TwoFactorDialogProps) {
    return (
        <Modal open={challenge !== undefined} title="Two-step sign-in" onClose={onClose} className="max-w-sm">
            {challenge && <CodeForm challenge={challenge} onClose={onClose} onSignedIn={onSignedIn} />}
        </Modal>
    );
}

function CodeForm({ challenge, onClose, onSignedIn }: Required<TwoFactorDialogProps> & { challenge: TwoFactorRequiredError }) {
    const [code, setCode] = useState('');
    const [remember, setRemember] = useState(true);
    const [error, setError] = useState<string>();
    const [busy, setBusy] = useState(false);

    async function submit() {
        setError(undefined);
        setBusy(true);
        try {
            onSignedIn(await challenge.retry(code.trim(), remember));
        } catch (failure) {
            // A wrong code is answered as "a code is still needed"; anything else (locked out, say) is shown as it is.
            setError(failure instanceof CodeNeeded ? failure.message : getErrorMessage(failure));
            setBusy(false);
        }
    }

    return (
        <form
            className="flex flex-col gap-4"
            onSubmit={event => {
                event.preventDefault();
                void submit();
            }}
        >
            <p>This is a new device. Enter the 6-digit code from your authenticator app, or one of your recovery codes.</p>
            <label className="flex flex-col gap-1">
                <span className="text-sm font-semibold">Verification code</span>
                <input
                    className={`input w-full text-lg tracking-widest ${error ? 'input-error' : ''}`}
                    value={code}
                    onChange={event => setCode(event.target.value)}
                    autoComplete="one-time-code"
                    maxLength={20}
                    autoFocus
                    required
                />
            </label>
            {error && (
                <div role="alert" className="alert alert-error alert-soft">
                    {error}
                </div>
            )}
            <label className="flex items-center gap-2 text-sm">
                <input
                    type="checkbox"
                    className="checkbox checkbox-sm"
                    checked={remember}
                    onChange={event => setRemember(event.target.checked)}
                />
                Don't ask again on this device for 90 days
            </label>
            <div className="flex justify-end gap-2">
                <button type="button" className="btn btn-ghost" onClick={onClose}>
                    Cancel
                </button>
                <button type="submit" className="btn btn-primary" disabled={busy || code.trim() === ''}>
                    {busy && <span className="loading loading-spinner loading-sm" />}
                    Verify
                </button>
            </div>
        </form>
    );
}
