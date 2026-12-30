import { Link, NavLink, Outlet, useNavigate } from 'react-router';
import { useAuth } from '../../auth/useAuth.ts';
import { Brand } from './Brand.tsx';
import { NotificationBell } from './NotificationBell.tsx';
import { ThemeToggle } from './ThemeToggle.tsx';

const navLinkClass = ({ isActive }: { isActive: boolean }) => `btn btn-sm shrink-0 ${isActive ? 'btn-primary' : 'btn-ghost'}`;

const accountLinks = [
    { to: '/student/profile', label: 'Profile' },
    { to: '/student/login-history', label: 'Login history' },
    { to: '/student/sessions', label: 'Signed-in devices' },
];

/** A lighter frame for readers: find a book and see where it is, without the staff menus. */
export function StudentLayout() {
    const { user, logout } = useAuth();
    const navigate = useNavigate();

    return (
        <div className="flex min-h-screen flex-col">
            <header className="navbar sticky top-0 z-30 flex-wrap gap-2 border-b border-base-300 bg-base-100 px-4">
                <div className="flex-none px-2">
                    <Brand className="text-xl" />
                </div>
                {/* Below the widest screens the links take a row of their own, which scrolls sideways if it has to. */}
                <div className="flex-1 xl:hidden" />
                <nav
                    className="order-last flex w-full items-center gap-1 overflow-x-auto pb-2 xl:order-none xl:w-auto xl:flex-1 xl:pb-0"
                    aria-label="Student"
                >
                    <NavLink to="/student" end className={navLinkClass}>
                        Dashboard
                    </NavLink>
                    <NavLink to="/student/books" className={navLinkClass}>
                        Find a book
                    </NavLink>
                    <NavLink to="/student/my-books" className={navLinkClass}>
                        My books
                    </NavLink>
                    <NavLink to="/student/loans" className={navLinkClass}>
                        Loan balance
                    </NavLink>
                    <NavLink to="/student/map" className={navLinkClass}>
                        Library map
                    </NavLink>
                    <NavLink to="/student/tables" className={navLinkClass}>
                        Reserve a table
                    </NavLink>
                    <NavLink to="/student/rooms" className={navLinkClass}>
                        Reserve a room
                    </NavLink>
                </nav>
                <ThemeToggle />
                <div className="flex flex-none items-center gap-2">
                    <NotificationBell />
                    <div className="dropdown dropdown-end">
                        <button
                            type="button"
                            tabIndex={0}
                            className="btn btn-circle btn-primary btn-sm"
                            aria-label="Account menu"
                        >
                            {(user?.userName ?? '?').charAt(0).toUpperCase()}
                        </button>
                        <ul
                            tabIndex={0}
                            className="dropdown-content menu z-40 mt-2 w-48 rounded-box border border-base-300 bg-base-100 p-2 shadow-lg"
                        >
                            <li className="menu-title truncate">{user?.userName}</li>
                            {/* Choosing a link drops focus, which is what closes this menu. */}
                            {accountLinks.map(link => (
                                <li key={link.to}>
                                    <Link to={link.to} onClick={() => (document.activeElement as HTMLElement | null)?.blur()}>
                                        {link.label}
                                    </Link>
                                </li>
                            ))}
                            <li>
                                <button
                                    type="button"
                                    onClick={() => {
                                        logout();
                                        navigate('/login', { replace: true });
                                    }}
                                >
                                    Sign out
                                </button>
                            </li>
                        </ul>
                    </div>
                </div>
            </header>

            <main className="flex flex-1 flex-col">
                <Outlet />
            </main>
        </div>
    );
}
