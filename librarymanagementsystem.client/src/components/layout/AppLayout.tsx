import { useRef, useState } from 'react';
import type { ReactNode } from 'react';
import { NavLink, Outlet, useNavigate } from 'react-router';
import { useAuth } from '../../auth/useAuth.ts';
import { Brand } from './Brand.tsx';
import { ClockWidget } from './ClockWidget.tsx';
import { ThemeToggle } from './ThemeToggle.tsx';
import {
    AnnouncementIcon,
    AuditIcon,
    AuthorIcon,
    BookIcon,
    CalendarIcon,
    ClockIcon,
    DashboardIcon,
    FloorIcon,
    GenreIcon,
    LanguageIcon,
    MapIcon,
    NewsIcon,
    RowIcon,
    SectionIcon,
    ShelfIcon,
    ShieldIcon,
    SignOutIcon,
    UserIcon,
    UsersIcon,
    WarningIcon,
} from '../ui/icons.tsx';
import { useDueCounts } from '../../api/loanInsights.ts';

interface NavItem {
    to: string;
    label: string;
    icon: ReactNode;
    end?: boolean;
    /** Only librarians and administrators see it. */
    staffOnly?: boolean;
}

interface NavGroup {
    /** Heading shown above the group; the first group has none. */
    title?: string;
    items: NavItem[];
}

const iconClass = 'h-5 w-5';

const navGroups: NavGroup[] = [
    {
        items: [
            { to: '/', label: 'Dashboard', icon: <DashboardIcon className={iconClass} />, end: true },
            { to: '/profile', label: 'My profile', icon: <UserIcon className={iconClass} /> },
            { to: '/sessions', label: 'My sessions', icon: <ShieldIcon className={iconClass} /> },
            { to: '/due-loans', label: 'Due & overdue', icon: <WarningIcon className={iconClass} />, staffOnly: true },
            { to: '/time-cards', label: 'Time cards', icon: <ClockIcon className={iconClass} />, staffOnly: true },
        ],
    },
    {
        title: 'Catalogue',
        items: [
            { to: '/books', label: 'Books', icon: <BookIcon className={iconClass} /> },
            { to: '/book-returns', label: 'Book returns', icon: <BookIcon className={iconClass} />, staffOnly: true },
            { to: '/penalty-fees', label: 'Penalty fees', icon: <BookIcon className={iconClass} />, staffOnly: true },
            { to: '/authors', label: 'Authors', icon: <AuthorIcon className={iconClass} /> },
            { to: '/genres', label: 'Genres', icon: <GenreIcon className={iconClass} /> },
            { to: '/languages', label: 'Languages', icon: <LanguageIcon className={iconClass} /> },
            { to: '/announcements', label: 'Announcements', icon: <AnnouncementIcon className={iconClass} /> },
            { to: '/news', label: 'News & FAQs', icon: <NewsIcon className={iconClass} />, staffOnly: true },
        ],
    },
    {
        title: 'Reading rooms',
        items: [
            { to: '/reading-rooms', label: 'Reading rooms', icon: <SectionIcon className={iconClass} />, staffOnly: true },
            { to: '/room-calendar', label: 'Room calendar', icon: <CalendarIcon className={iconClass} />, staffOnly: true },
            { to: '/reservations', label: 'Table reservations', icon: <ClockIcon className={iconClass} />, staffOnly: true },
            { to: '/room-reservations', label: 'Room reservations', icon: <ClockIcon className={iconClass} />, staffOnly: true },
            { to: '/tables', label: 'Tables', icon: <SectionIcon className={iconClass} />, staffOnly: true },
        ],
    },
    {
        title: 'Library layout',
        items: [
            { to: '/map', label: 'Library map', icon: <MapIcon className={iconClass} /> },
            { to: '/floors', label: 'Floors', icon: <FloorIcon className={iconClass} /> },
            { to: '/shelves', label: 'Shelves', icon: <ShelfIcon className={iconClass} /> },
            { to: '/rows', label: 'Rows', icon: <RowIcon className={iconClass} /> },
            { to: '/sections', label: 'Sections', icon: <SectionIcon className={iconClass} /> },
        ],
    },
];

// Only shown to administrators.
const adminGroup: NavGroup = {
    title: 'Administration',
    items: [
        { to: '/users', label: 'Users', icon: <UsersIcon className={iconClass} /> },
        { to: '/roles', label: 'Roles', icon: <ShieldIcon className={iconClass} /> },
        { to: '/audit-log', label: 'Audit log', icon: <AuditIcon className={iconClass} /> },
    ],
};

/** How many loans are late (red) and how many are about to fall due (amber), beside the sidebar button. */
function DueBadges({ overdue, dueSoon }: { overdue: number; dueSoon: number }) {
    return (
        <span className="ml-auto flex gap-1">
            {overdue > 0 && (
                <span className="badge badge-error badge-sm" title={`${overdue} overdue`}>
                    {overdue}
                    <span className="sr-only"> overdue</span>
                </span>
            )}
            {dueSoon > 0 && (
                <span className="badge badge-warning badge-sm" title={`${dueSoon} due soon`}>
                    {dueSoon}
                    <span className="sr-only"> due soon</span>
                </span>
            )}
        </span>
    );
}

export function AppLayout() {
    const { user, isAdmin, isStaff, logout } = useAuth();
    const due = useDueCounts(isStaff).data;
    const groups = isAdmin ? [...navGroups, adminGroup] : navGroups;
    // Time cards, reservations and tables belong to librarians and administrators only.
    // A group with nothing left in it is dropped, so no heading stands on its own.
    const visibleGroups = groups
        .map(group => ({ ...group, items: group.items.filter(item => isStaff || !item.staffOnly) }))
        .filter(group => group.items.length > 0);
    // The profile at the foot of the sidebar: the user's name if they gave one, and the first letter of their user name.
    const displayName = [user?.firstName, user?.lastName].filter(Boolean).join(' ') || user?.userName || 'Signed in';
    const initial = (user?.userName ?? '?').charAt(0).toUpperCase();
    const roleLabel = isAdmin ? 'Administrator' : isStaff ? 'Librarian' : 'Member';
    const navigate = useNavigate();
    const handleLogout = () => {
        logout();
        navigate('/login', { replace: true });
    };

    const drawerToggle = useRef<HTMLInputElement>(null);
    // Desktop: the sidebar can be collapsed away. Mobile always starts closed and slides over the page.
    const [sidebarOpen, setSidebarOpen] = useState(() => {
        try {
            return localStorage.getItem('lms.sidebarOpen') !== 'false';
        } catch {
            return true;
        }
    });

    const toggleSidebar = () => {
        if (window.matchMedia('(min-width: 1024px)').matches) {
            setSidebarOpen(open => {
                try {
                    localStorage.setItem('lms.sidebarOpen', String(!open));
                } catch {
                    // Preference just won't persist.
                }
                return !open;
            });
        } else if (drawerToggle.current) {
            drawerToggle.current.checked = !drawerToggle.current.checked;
        }
    };
    const closeDrawer = () => {
        if (drawerToggle.current) drawerToggle.current.checked = false;
    };

    return (
        <div className={`drawer ${sidebarOpen ? 'lg:drawer-open' : ''}`}>
            <input id="app-drawer" ref={drawerToggle} type="checkbox" className="drawer-toggle" />

            <div className="drawer-content flex min-h-screen flex-col">
                <header className="navbar sticky top-0 z-30 border-b border-base-300 bg-base-100">
                    <div className="flex-none">
                        <button
                            type="button"
                            className="btn btn-square btn-ghost"
                            aria-label={sidebarOpen ? 'Collapse sidebar' : 'Expand sidebar'}
                            aria-expanded={sidebarOpen}
                            aria-controls="app-sidebar"
                            onClick={toggleSidebar}
                        >
                            <svg
                                xmlns="http://www.w3.org/2000/svg"
                                className="h-5 w-5"
                                fill="none"
                                viewBox="0 0 24 24"
                                stroke="currentColor"
                                strokeWidth="2"
                                aria-hidden="true"
                            >
                                <path strokeLinecap="round" strokeLinejoin="round" d="M4 6h16M4 12h16M4 18h16" />
                            </svg>
                        </button>
                    </div>
                    {/* The sidebar carries the name when it is open, so the header only shows it when the sidebar is away. */}
                    <div className="min-w-0 flex-1 px-2">
                        <Brand className={`text-xl ${sidebarOpen ? 'lg:hidden' : ''}`} />
                    </div>
                    {isStaff && <ClockWidget />}
                    <ThemeToggle />
                    {/* On phones this moves into the menu. */}
                    <div className="hidden flex-none items-center gap-2 pl-2 sm:flex">
                        <span className="text-sm">{user?.userName}</span>
                        <button className="btn btn-ghost btn-sm" onClick={handleLogout}>
                            Sign out
                        </button>
                    </div>
                </header>

                <main className="flex flex-1 flex-col">
                    <Outlet />
                </main>
            </div>

            <div className="drawer-side z-40">
                <label htmlFor="app-drawer" aria-label="Close menu" className="drawer-overlay" />
                <aside id="app-sidebar" className="flex min-h-full w-64 flex-col bg-base-200">
                    <div className="px-6 py-5">
                        <Brand className="text-2xl" />
                    </div>
                    <nav aria-label="Main">
                        {visibleGroups.map((group, index) => (
                            <div key={group.title ?? 'main'}>
                                {index > 0 && <div className="divider my-1 px-6" role="separator" />}
                                <ul className="menu w-full gap-1 px-3" aria-label={group.title}>
                                    {group.title && <li className="menu-title">{group.title}</li>}
                                    {group.items.map(item => (
                                        <li key={item.to}>
                                            <NavLink
                                                to={item.to}
                                                end={item.end}
                                                onClick={closeDrawer}
                                                className={({ isActive }) => (isActive ? 'menu-active' : '')}
                                            >
                                                {item.icon}
                                                {item.label}
                                                {item.to === '/due-loans' && due && <DueBadges overdue={due.overdue} dueSoon={due.dueSoon} />}
                                            </NavLink>
                                        </li>
                                    ))}
                                </ul>
                            </div>
                        ))}
                        {/* On phones the header has no room for it, so it closes the menu, under Administration. */}
                        <ul className="menu w-full px-3 sm:hidden">
                            <li>
                                <button type="button" onClick={handleLogout}>
                                    <SignOutIcon className={iconClass} />
                                    Sign out
                                </button>
                            </li>
                        </ul>
                    </nav>
                    {/* Who is signed in: a round profile icon with their initial, kept in view at the foot of the sidebar. */}
                    <div className="sticky bottom-0 mt-auto flex items-center gap-3 border-t border-base-300 bg-base-200 px-5 py-3">
                        <div className="avatar avatar-placeholder" aria-hidden="true">
                            <div className="w-10 rounded-full bg-primary text-primary-content">
                                <span className="text-lg font-semibold">{initial}</span>
                            </div>
                        </div>
                        <div className="min-w-0 flex-1">
                            <div className="truncate text-sm font-semibold">{displayName}</div>
                            <div className="truncate text-xs opacity-70">{roleLabel}</div>
                        </div>
                    </div>
                </aside>
            </div>
        </div>
    );
}
