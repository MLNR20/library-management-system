import { Link, useLocation } from 'react-router';
import { useAuth } from '../auth/useAuth.ts';
import { Page } from '../components/layout/Page.tsx';
import { TwoFactorSettings } from '../components/profile/TwoFactorSettings.tsx';

/** The signed-in user's account: who they are and how they sign in. Shared by the reader and staff views. */
export function ProfilePage() {
    const { user, roles } = useAuth();
    // The same page is mounted under /student and at the root; its links stay in the view they were opened from.
    const base = useLocation().pathname.startsWith('/student') ? '/student' : '';
    const fullName = [user?.firstName, user?.lastName].filter(Boolean).join(' ') || user?.userName || '';

    const details = [
        { label: 'Name', value: fullName },
        { label: 'User name', value: user?.userName },
        { label: 'Email', value: user?.email },
        { label: 'Role', value: roles.join(', ') || 'Member' },
    ];

    return (
        <Page title="Profile">
            <div className="grid grid-cols-1 items-start gap-6 lg:grid-cols-12">
                <section aria-label="Account" className="card card-border bg-base-100 lg:col-span-5">
                    <div className="card-body gap-4">
                        <div className="flex items-center gap-3">
                            <div className="avatar avatar-placeholder" aria-hidden="true">
                                <div className="w-14 rounded-full bg-primary text-primary-content">
                                    <span className="text-xl font-semibold">{(user?.userName ?? '?').charAt(0).toUpperCase()}</span>
                                </div>
                            </div>
                            <h2 className="card-title min-w-0 break-words">{fullName}</h2>
                        </div>
                        <dl className="flex flex-col gap-3">
                            {details.map(({ label, value }) => (
                                <div key={label}>
                                    <dt className="text-xs uppercase opacity-60">{label}</dt>
                                    <dd className="break-words">{value}</dd>
                                </div>
                            ))}
                        </dl>
                        <div className="flex flex-wrap gap-2">
                            <Link to={`${base}/login-history`} className="btn btn-outline btn-sm">
                                Login history
                            </Link>
                            <Link to={`${base}/sessions`} className="btn btn-outline btn-sm">
                                Signed-in devices
                            </Link>
                        </div>
                    </div>
                </section>

                <div className="lg:col-span-7">
                    <TwoFactorSettings />
                </div>
            </div>
        </Page>
    );
}
