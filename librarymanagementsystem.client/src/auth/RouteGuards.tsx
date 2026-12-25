import { Navigate, Outlet, useLocation } from 'react-router';
import { Page } from '../components/layout/Page.tsx';
import { homePathFor } from './homePath.ts';
import { useAuth } from './useAuth.ts';

/** Renders the nested routes only for a signed-in user; visitors to the site root see the landing page, everyone else the login page. */
export function RequireAuth() {
    const { user } = useAuth();
    const location = useLocation();

    if (!user && location.pathname === '/') return <Navigate to="/welcome" replace />;
    if (!user) return <Navigate to="/login" replace state={{ from: location.pathname + location.search }} />;
    return <Outlet />;
}

/** Nested routes for administrators only. The API enforces this too; this just keeps everyone else off dead pages. */
export function RequireAdmin() {
    const { isAdmin } = useAuth();

    if (!isAdmin) {
        return (
            <Page title="Not allowed">
                <div role="alert" className="alert alert-warning alert-soft">
                    You need the Administrator role to see this page. If you were just given it, sign out and back in.
                </div>
            </Page>
        );
    }
    return <Outlet />;
}

/**
 * The management app is for librarians and administrators only. Everyone else (students, visitors) is sent to the
 * readers' view, however they got here: a typed address, a bookmark, or the page someone else signed out from.
 */
export function RequireStaff() {
    const { roles } = useAuth();
    const home = homePathFor(roles);

    if (home !== '/') return <Navigate to={home} replace />;
    return <Outlet />;
}

/** Login and register pages: a signed-in user has no business here, so they go to the page they wanted or their role's home. */
export function GuestOnly() {
    const { user, roles } = useAuth();
    const location = useLocation();

    const from = (location.state as { from?: string } | null)?.from;
    if (user) return <Navigate to={from ?? homePathFor(roles)} replace />;
    return <Outlet />;
}
