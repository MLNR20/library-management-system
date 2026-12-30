import { useEffect, useState } from 'react';
import {
    useDisableTwoFactor,
    useEnableTwoFactor,
    useForgetDevice,
    useNewRecoveryCodes,
    useStartTwoFactor,
    useTwoFactor,
} from '../../api/security.ts';
import type { TwoFactorStatus } from '../../api/security.ts';
import { describeDevice } from '../../api/sessions.ts';
import { getErrorMessage } from '../../lib/api.ts';
import { PasswordInput } from '../form/PasswordInput.tsx';

const formatter = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium' });

/** Turning two-step sign-in on and off, and the devices that are no longer asked for a code. */
export function TwoFactorSettings() {
    const status = useTwoFactor();
    // Kept here, not in the setup steps: the status flips to "on" while they are still on screen.
    const [recoveryCodes, setRecoveryCodes] = useState<string[]>();

    return (
        <section aria-labelledby="two-factor-heading" className="card card-border bg-base-100">
            <div className="card-body gap-4">
                <div className="flex flex-wrap items-center justify-between gap-2">
                    <h2 id="two-factor-heading" className="card-title">
                        Two-step sign-in
                    </h2>
                    {status.data && (
                        <span className={`badge ${status.data.enabled ? 'badge-success' : 'badge-ghost'}`}>
                            {status.data.enabled ? 'On' : 'Off'}
                        </span>
                    )}
                </div>
                <p className="text-sm opacity-70">
                    A new device needs your password and a code from an authenticator app such as Google Authenticator or
                    Microsoft Authenticator. You can stay signed in on several devices at once.
                </p>

                {status.isError ? (
                    <div role="alert" className="alert alert-error alert-soft">
                        {getErrorMessage(status.error)}
                    </div>
                ) : !status.data ? (
                    <span className="loading loading-spinner" />
                ) : recoveryCodes ? (
                    <RecoveryCodes codes={recoveryCodes} onDone={() => setRecoveryCodes(undefined)} />
                ) : status.data.enabled ? (
                    <Enabled status={status.data} onNewCodes={setRecoveryCodes} />
                ) : (
                    <Setup hasPassword={status.data.hasPassword} onEnabled={setRecoveryCodes} />
                )}
            </div>
        </section>
    );
}

/** Off: confirm the password, scan the key into an authenticator app, then type the code it shows. */
function Setup({ hasPassword, onEnabled }: { hasPassword: boolean; onEnabled: (codes: string[]) => void }) {
    const start = useStartTwoFactor();
    const enable = useEnableTwoFactor();
    const [password, setPassword] = useState('');
    const [code, setCode] = useState('');

    if (!start.data) {
        return (
            <form
                className="flex max-w-sm flex-col gap-3"
                onSubmit={event => {
                    event.preventDefault();
                    start.mutate(hasPassword ? password : null);
                }}
            >
                {hasPassword && (
                    <label className="flex flex-col gap-1">
                        <span className="text-sm font-semibold">Confirm your password</span>
                        <PasswordInput
                            value={password}
                            onChange={event => setPassword(event.target.value)}
                            autoComplete="current-password"
                            required
                        />
                    </label>
                )}
                <ErrorAlert error={start.error} />
                <button type="submit" className="btn btn-primary self-start" disabled={start.isPending}>
                    Set up two-step sign-in
                </button>
            </form>
        );
    }

    return (
        <form
            className="flex max-w-md flex-col gap-3"
            onSubmit={event => {
                event.preventDefault();
                enable.mutate(code, { onSuccess: onEnabled });
            }}
        >
            <p className="font-semibold">1. Scan this with your authenticator app</p>
            <QrCode value={start.data.authenticatorUri} />
            <p className="text-sm opacity-70">Can't scan it? Type this key into the app instead:</p>
            <code className="select-all break-all rounded-box bg-base-200 px-3 py-2 text-base">
                {start.data.sharedKey.match(/.{1,4}/g)?.join(' ')}
            </code>
            <a href={start.data.authenticatorUri} className="link link-primary self-start text-sm">
                On this phone? Open it in your authenticator app
            </a>
            <label className="flex flex-col gap-1">
                <span className="font-semibold">2. Enter the 6-digit code the app shows</span>
                <input
                    className="input w-full text-lg tracking-widest"
                    value={code}
                    onChange={event => setCode(event.target.value)}
                    inputMode="numeric"
                    autoComplete="one-time-code"
                    maxLength={20}
                    required
                />
            </label>
            <ErrorAlert error={enable.error} />
            <div className="flex gap-2">
                <button type="submit" className="btn btn-primary" disabled={enable.isPending || code.trim() === ''}>
                    Turn on
                </button>
                <button type="button" className="btn btn-ghost" onClick={() => start.reset()}>
                    Cancel
                </button>
            </div>
        </form>
    );
}

/** The setup address as a QR code. It is drawn in the browser, so the key is not sent anywhere else to be drawn. */
function QrCode({ value }: { value: string }) {
    const [image, setImage] = useState<string>();

    useEffect(() => {
        let current = true;
        // Loaded on demand: only people setting this up need the library.
        import('qrcode')
            .then(qr => qr.toDataURL(value, { width: 220, margin: 4 }))
            .then(url => {
                if (current) setImage(url);
            })
            // The key below does the same job, so a failure only leaves the picture out.
            .catch(() => {});
        return () => {
            current = false;
        };
    }, [value]);

    if (!image) return <div className="skeleton size-[220px]" aria-hidden="true" />;

    return <img src={image} width={220} height={220} alt="QR code for your authenticator app" className="rounded-box" />;
}

/** Shown once, straight after the codes are made. */
function RecoveryCodes({ codes, onDone }: { codes: string[]; onDone: () => void }) {
    return (
        <div className="flex max-w-md flex-col gap-3">
            <div role="status" className="alert alert-warning alert-soft">
                Save these recovery codes somewhere safe. They are shown only now, and each works once if you lose your phone.
            </div>
            <ul className="grid grid-cols-2 gap-2 rounded-box bg-base-200 p-3 font-mono">
                {codes.map(code => (
                    <li key={code}>{code}</li>
                ))}
            </ul>
            <div className="flex gap-2">
                <button type="button" className="btn btn-outline" onClick={() => void navigator.clipboard?.writeText(codes.join('\n'))}>
                    Copy
                </button>
                <button type="button" className="btn btn-primary" onClick={onDone}>
                    I have saved them
                </button>
            </div>
        </div>
    );
}

/** On: the remembered devices, fresh recovery codes, and turning it off. The last two need a current code. */
function Enabled({ status, onNewCodes }: { status: TwoFactorStatus; onNewCodes: (codes: string[]) => void }) {
    const forget = useForgetDevice();
    const disable = useDisableTwoFactor();
    const renew = useNewRecoveryCodes();
    const [code, setCode] = useState('');
    const blank = code.trim() === '';

    return (
        <div className="flex flex-col gap-6">
            <div className="flex flex-col gap-2">
                <h3 className="font-bold">Remembered devices</h3>
                <p className="text-sm opacity-70">
                    These sign in without a code. Forgetting one asks for a code there next time; it does not sign it out.
                </p>
                <ErrorAlert error={forget.error} />
                {status.devices.length === 0 ? (
                    <p className="text-sm">No device is remembered.</p>
                ) : (
                    <ul className="flex flex-col gap-2">
                        {status.devices.map(device => (
                            <li
                                key={device.id}
                                className="flex flex-wrap items-center justify-between gap-2 rounded-box border border-base-300 p-3"
                            >
                                <div>
                                    <p className="flex items-center gap-2 font-semibold">
                                        {describeDevice(device.userAgent)}
                                        {device.isCurrent && <span className="badge badge-success badge-sm">This device</span>}
                                    </p>
                                    <p className="text-sm opacity-70">
                                        Last used {formatter.format(new Date(device.lastUsedAtUtc))} · Until{' '}
                                        {formatter.format(new Date(device.expiresAtUtc))}
                                    </p>
                                </div>
                                <button
                                    type="button"
                                    className="btn btn-ghost btn-sm"
                                    disabled={forget.isPending}
                                    onClick={() => forget.mutate(device.id)}
                                >
                                    Forget
                                </button>
                            </li>
                        ))}
                    </ul>
                )}
            </div>

            <form className="flex max-w-md flex-col gap-3" onSubmit={event => event.preventDefault()}>
                <h3 className="font-bold">Recovery codes and turning it off</h3>
                <p className="text-sm opacity-70">
                    {status.recoveryCodesLeft} recovery {status.recoveryCodesLeft === 1 ? 'code' : 'codes'} left. Enter a current
                    code to make new ones or to turn two-step sign-in off.
                </p>
                <input
                    className="input w-full"
                    value={code}
                    onChange={event => setCode(event.target.value)}
                    aria-label="Verification code"
                    placeholder="Code from your app"
                    autoComplete="one-time-code"
                    maxLength={20}
                />
                <ErrorAlert error={renew.error ?? disable.error} />
                <div className="flex flex-wrap gap-2">
                    <button
                        type="button"
                        className="btn btn-outline"
                        disabled={blank || renew.isPending}
                        onClick={() => {
                            disable.reset();
                            renew.mutate(code, { onSuccess: onNewCodes });
                        }}
                    >
                        New recovery codes
                    </button>
                    <button
                        type="button"
                        className="btn btn-outline btn-error"
                        disabled={blank || disable.isPending}
                        onClick={() => {
                            renew.reset();
                            disable.mutate(code);
                        }}
                    >
                        Turn off
                    </button>
                </div>
            </form>
        </div>
    );
}

function ErrorAlert({ error }: { error: Error | null }) {
    if (!error) return null;
    return (
        <div role="alert" className="alert alert-error alert-soft">
            {getErrorMessage(error)}
        </div>
    );
}
