import { useMemo, useState } from 'react';
import { Bar, BarChart, CartesianGrid, Cell, Legend, Line, LineChart, Pie, PieChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { Page } from '../components/layout/Page.tsx';
import { StatCard } from '../components/ui/Card.tsx';
import { AuthorIcon, BookIcon, GenreIcon, LoanIcon } from '../components/ui/icons.tsx';
import { authorHooks, BookStatus, bookHooks, bookStatusLabels, genreHooks } from '../api/resources.ts';
import { statusColors } from '../components/library-map/palette.ts';
import { getErrorMessage } from '../lib/api.ts';
import { useGenrePopularity } from '../api/genrePopularity.ts';
import { useDailyLoans } from '../api/loanInsights.ts';
import { DueStatCards } from '../components/dashboard/DueStatCards.tsx';
import { MostBorrowedBooks, NeverBorrowedBooks } from '../components/dashboard/BookRankings.tsx';
import { categories } from '../components/dashboard/categories.ts';
import { DashboardSection, DashboardTabs } from '../components/dashboard/DashboardSection.tsx';
import { useAttentionCount } from '../components/dashboard/useAttentionCount.ts';
import {
    BooksToHandOver,
    ExpiringSubscriptions,
    LoanFollowUp,
    ReturnsToApprove,
    RoomsToApprove,
    TodaysBookings,
} from '../components/dashboard/StaffQueues.tsx';

const tooltipStyle = {
    background: 'var(--color-base-100)',
    border: '1px solid var(--color-base-300)',
    borderRadius: 'var(--radius-box)',
};

interface ChartCardProps {
    title: string;
    description?: string;
    empty: boolean;
    emptyMessage?: string;
    children: React.ReactNode;
    /** A control shown beside the title. */
    actions?: React.ReactNode;
    /** Height of the chart area. */
    chartClassName?: string;
}

function ChartCard({ title, actions, description, empty, emptyMessage = 'Nothing to chart yet.', children, chartClassName = 'h-72' }: ChartCardProps) {
    return (
        <div className="card card-border border-base-content/15 bg-base-100">
            <div className="card-body">
                <div className="flex flex-wrap items-center justify-between gap-2">
                    <h3 className="card-title text-base">{title}</h3>
                    {actions}
                </div>
                {description && <p className="grow-0 text-sm opacity-70">{description}</p>}
                {empty ? (
                    <p className="py-16 text-center text-sm opacity-60">{emptyMessage}</p>
                ) : (
                    <div className={chartClassName}>{children}</div>
                )}
            </div>
        </div>
    );
}

const shortDay = new Intl.DateTimeFormat(undefined, { month: 'short', day: 'numeric' });

/** Books lent on each of the last 30 days. The server sends plain dates, read here as local midnight. */
function LoansOverTime() {
    const daily = useDailyLoans(30);
    const points = (daily.data ?? []).map(day => ({ name: shortDay.format(new Date(`${day.date}T00:00`)), count: day.count }));
    const total = points.reduce((sum, point) => sum + point.count, 0);

    return (
        <ChartCard
            title="Loans over time"
            description={`Books lent on each of the last 30 days${daily.data ? `: ${total} in all` : ''}.`}
            empty={total === 0}
            emptyMessage={
                daily.isError
                    ? `Could not load the loans: ${getErrorMessage(daily.error)}`
                    : daily.isLoading
                      ? 'Counting loans...'
                      : 'No books were lent in the last 30 days.'
            }
        >
            <ResponsiveContainer width="100%" height="100%">
                <LineChart data={points} margin={{ top: 8, right: 16, bottom: 8, left: 0 }}>
                    <CartesianGrid strokeDasharray="3 3" stroke="var(--color-base-300)" vertical={false} />
                    <XAxis dataKey="name" minTickGap={24} tick={{ fill: 'currentColor', fontSize: 12 }} />
                    <YAxis allowDecimals={false} width={32} tick={{ fill: 'currentColor', fontSize: 12 }} />
                    <Tooltip contentStyle={tooltipStyle} />
                    <Line type="linear" dataKey="count" name="Loans" stroke="var(--color-primary)" strokeWidth={2} dot={false} activeDot={{ r: 5 }} />
                </LineChart>
            </ResponsiveContainer>
        </ChartCard>
    );
}

/** The ten genres borrowed from most, counted by the server. */
function PopularGenres({ days, onDaysChange }: { days?: number; onDaysChange: (days?: number) => void }) {
    const popularity = useGenrePopularity(days);
    const top = (popularity.data ?? []).slice(0, 10).map(genre => ({ name: genre.genreName, count: genre.borrowCount }));

    return (
        <ChartCard
            title="Popular genres"
            actions={
                <select
                    className="select select-sm w-auto"
                    aria-label="Period for popular genres"
                    value={days ?? ''}
                    onChange={event => onDaysChange(event.target.value ? Number(event.target.value) : undefined)}
                >
                    <option value="">All time</option>
                    <option value="30">Last 30 days</option>
                    <option value="90">Last 90 days</option>
                    <option value="365">Last year</option>
                </select>
            }
            description="Ranked by how many times their books have been borrowed."
            empty={top.length === 0}
            emptyMessage={
                popularity.isError
                    ? `Could not load the ranking: ${getErrorMessage(popularity.error)}`
                    : popularity.isLoading
                      ? 'Counting loans...'
                      : days
                        ? 'No books were borrowed in this period.'
                        : 'No books have been borrowed yet.'
            }
        >
            <ResponsiveContainer width="100%" height="100%">
                <BarChart data={top} layout="vertical" margin={{ top: 8, right: 16, bottom: 8, left: 8 }}>
                    <CartesianGrid strokeDasharray="3 3" stroke="var(--color-base-300)" horizontal={false} />
                    <XAxis type="number" allowDecimals={false} tick={{ fill: 'currentColor', fontSize: 12 }} />
                    <YAxis type="category" dataKey="name" width={180} interval={0} tick={{ fill: 'currentColor', fontSize: 12 }} />
                    <Tooltip contentStyle={tooltipStyle} cursor={{ fill: 'var(--color-base-200)' }} />
                    <Bar dataKey="count" name="Borrows" fill="var(--color-accent)" radius={[0, 4, 4, 0]} />
                </BarChart>
            </ResponsiveContainer>
        </ChartCard>
    );
}

function countBy<T>(items: T[], key: (item: T) => string): { name: string; count: number }[] {
    const counts = new Map<string, number>();
    for (const item of items) counts.set(key(item), (counts.get(key(item)) ?? 0) + 1);
    return [...counts].map(([name, count]) => ({ name, count })).sort((a, b) => b.count - a.count || a.name.localeCompare(b.name));
}

export function DashboardPage() {
    const books = bookHooks.useList().data;
    const authors = authorHooks.useList().data?.filter(author => !author.isArchived);
    const genres = genreHooks.useList().data;
    const waiting = useAttentionCount();
    const [genreDays, setGenreDays] = useState<number>();

    const count = (items: unknown[] | undefined) => items?.length ?? '—';
    const borrowed = books?.filter(b => b.status === BookStatus.Borrowed).length;

    const byGenre = useMemo(() => countBy(books ?? [], book => book.genreName), [books]);
    const byStatus = useMemo(
        () =>
            Object.values(BookStatus)
                .map(status => ({
                    name: bookStatusLabels[status],
                    count: (books ?? []).filter(book => book.status === status).length,
                    color: statusColors[status],
                }))
                .filter(entry => entry.count > 0),
        [books],
    );
    // A book can sit on several floors; it counts once for each.
    const byFloor = useMemo(
        () => countBy((books ?? []).flatMap(book => [...new Set(book.rows.map(row => row.floorName))]), floor => floor),
        [books],
    );

    return (
        <Page title="Dashboard" description="What needs doing today, and how the library is doing.">
            <div className="flex flex-col gap-8">
                {/* The loan counts, then the catalogue's: a row each from tablets up, two to a row on phones. */}
                <div className="grid grid-cols-2 gap-3 sm:grid-cols-3 sm:gap-4">
                    <StatCard label="Borrowed" value={borrowed ?? '—'} hint="Currently on loan" icon={<LoanIcon />} />
                    <DueStatCards />
                    <StatCard label="Books" value={count(books)} hint="Titles in the catalogue" icon={<BookIcon />} />
                    <StatCard label="Authors" value={count(authors)} hint="Writers on record" icon={<AuthorIcon />} />
                    <StatCard label="Genres" value={count(genres)} hint="Subjects covered" icon={<GenreIcon />} />
                </div>

                <DashboardTabs
                    tabs={[
                        {
                            category: categories.attention,
                            badge: waiting,
                            content: (
                                <div className="grid grid-cols-1 items-start gap-4 lg:grid-cols-2">
                                    <BooksToHandOver />
                                    <RoomsToApprove />
                                    <ReturnsToApprove />
                                    <LoanFollowUp />
                                </div>
                            ),
                        },
                        {
                            category: categories.trends,
                            content: (
                                <div className="flex flex-col gap-4">
                                    <LoansOverTime />
                                    <div className="grid grid-cols-1 items-start gap-4 lg:grid-cols-2">
                                        <PopularGenres days={genreDays} onDaysChange={setGenreDays} />
                                        <MostBorrowedBooks />
                                    </div>
                                </div>
                            ),
                        },
                        {
                            category: categories.collection,
                            content: (
                                <div className="grid grid-cols-1 items-start gap-4 lg:grid-cols-2">
                                    {/* Bars run sideways so that every genre's name can be read. */}
                                    <ChartCard title="Books by genre" empty={byGenre.length === 0} chartClassName="h-[28rem]">
                                        <ResponsiveContainer width="100%" height="100%">
                                            <BarChart data={byGenre} layout="vertical" margin={{ top: 8, right: 16, bottom: 8, left: 8 }}>
                                                <CartesianGrid strokeDasharray="3 3" stroke="var(--color-base-300)" horizontal={false} />
                                                <XAxis type="number" allowDecimals={false} tick={{ fill: 'currentColor', fontSize: 12 }} />
                                                <YAxis type="category" dataKey="name" width={180} interval={0} tick={{ fill: 'currentColor', fontSize: 12 }} />
                                                <Tooltip contentStyle={tooltipStyle} cursor={{ fill: 'var(--color-base-200)' }} />
                                                <Bar dataKey="count" name="Books" fill="var(--color-primary)" radius={[0, 4, 4, 0]} />
                                            </BarChart>
                                        </ResponsiveContainer>
                                    </ChartCard>

                                    <ChartCard title="Books by status" empty={byStatus.length === 0}>
                                        <ResponsiveContainer width="100%" height="100%">
                                            <PieChart>
                                                <Pie data={byStatus} dataKey="count" nameKey="name" innerRadius="55%" outerRadius="85%" paddingAngle={2}>
                                                    {byStatus.map(entry => (
                                                        <Cell key={entry.name} fill={entry.color} stroke="var(--color-base-100)" />
                                                    ))}
                                                </Pie>
                                                <Tooltip contentStyle={tooltipStyle} />
                                                <Legend />
                                            </PieChart>
                                        </ResponsiveContainer>
                                    </ChartCard>

                                    <ChartCard title="Books by floor" empty={byFloor.length === 0}>
                                        <ResponsiveContainer width="100%" height="100%">
                                            <BarChart data={byFloor} layout="vertical" margin={{ top: 8, right: 16, bottom: 8, left: 8 }}>
                                                <CartesianGrid strokeDasharray="3 3" stroke="var(--color-base-300)" horizontal={false} />
                                                <XAxis type="number" allowDecimals={false} tick={{ fill: 'currentColor', fontSize: 12 }} />
                                                <YAxis type="category" dataKey="name" width={100} tick={{ fill: 'currentColor', fontSize: 12 }} />
                                                <Tooltip contentStyle={tooltipStyle} cursor={{ fill: 'var(--color-base-200)' }} />
                                                <Bar dataKey="count" name="Books" fill="var(--color-secondary)" radius={[0, 4, 4, 0]} />
                                            </BarChart>
                                        </ResponsiveContainer>
                                    </ChartCard>
                                    <NeverBorrowedBooks />
                                </div>
                            ),
                        },
                    ]}
                />

                <DashboardSection category={categories.today}>
                    <div className="grid grid-cols-1 items-start gap-4 lg:grid-cols-2">
                        <TodaysBookings />
                        <ExpiringSubscriptions />
                    </div>
                </DashboardSection>
            </div>
        </Page>
    );
}
