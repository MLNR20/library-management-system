import { DataTable } from '../components/data-table/DataTable.tsx';
import { createDataTableColumnHelper } from '../components/data-table/tableConfig.ts';
import { useMemo, useState } from 'react';
import { Link } from 'react-router';
import { Page } from '../components/layout/Page.tsx';
import { StatCard, StatCardSkeleton } from '../components/ui/Card.tsx';
import { EmptyState } from '../components/ui/EmptyState.tsx';
import libraryIllustration from '../assets/illustrations/library-bro.svg';
import studyingIllustration from '../assets/illustrations/studying-bro.svg';
import { BanknotesIcon, CheckCircleIcon, LoanIcon, ReceiptIcon, WarningIcon } from '../components/ui/icons.tsx';
import { BorrowingStatus, useBorrowings } from '../api/borrowings.ts';
import { penaltyFeePages, PenaltyFeeStatus, usePenaltyFees } from '../api/penalties.ts';
import { feeColumns, feeStatusFilter } from '../components/penalties/penaltyColumns.tsx';
import type { Borrowing } from '../api/borrowings.ts';
import { formatDay } from '../api/bookReservations.ts';
import { getErrorMessage } from '../lib/api.ts';

const feeFilters = [feeStatusFilter];
const feeSource = penaltyFeePages(true);
const lateFilter = (late: string) => ({
    id: 'late',
    label: 'Loans',
    options: [
        { value: 'true', label: late },
        { value: 'false', label: 'On time' },
    ],
});
const openFilters = [lateFilter('Overdue')];
const returnedFilters = [lateFilter('Returned late')];
const loanSource = (returned: boolean) => ({
    queryKey: ['borrowings'],
    url: '/borrowings/page',
    params: { returned },
    refetchInterval: 30 * 1000,
});
const amount = new Intl.NumberFormat(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 });

const description = 'The books you have on loan and any penalty for returning them late. Bring a book back by its due date to avoid one.';

/**
 * What the student owes the library: loans still out, which of them are late, and the penalty that has built up. A loan's
 * penalty keeps growing a day at a time while it is overdue and is fixed once a librarian approves the return.
 */
export function StudentLoanBalancePage() {
    const borrowings = useBorrowings();
    const loans = borrowings.data;
    const fees = usePenaltyFees(true);
    const [tab, setTab] = useState<'open' | 'returned'>('open');

    // The tables need stable arrays, so split the loans once per fetch.
    const { open, returned } = useMemo(
        () => ({
            open: (loans ?? []).filter(loan => loan.returnedAtUtc === null),
            // A loan closed with a fee is listed with the fees, not as a return.
            returned: (loans ?? []).filter(loan => loan.returnedAtUtc !== null && loan.status !== BorrowingStatus.ForReimbursement),
        }),
        [loans],
    );
    const overdue = open.filter(loan => loan.isOverdue);
    const owed = (fees.data ?? [])
        .filter(fee => fee.status === PenaltyFeeStatus.Unpaid)
        .reduce((total, fee) => total + fee.penaltyAmount, 0);
    const accruing = sum(open) + owed;
    const charged = sum(returned);
    const lateReturns = returned.filter(loan => loan.penaltyAmount > 0);

    // With no loans at all, the empty state introduces the page itself, so the header is not shown.
    const isEmpty = !borrowings.isError && !borrowings.isLoading && (loans ?? []).length === 0 && !fees.data?.length;

    return (
        <Page title="Loan balance" description={isEmpty ? undefined : description} hideHeader={isEmpty}>
            {borrowings.isError ? (
                <div role="alert" className="alert alert-error alert-soft">
                    Could not load your loans: {getErrorMessage(borrowings.error)}
                </div>
            ) : borrowings.isLoading ? (
                <LoansSkeleton />
            ) : isEmpty ? (
                <EmptyState
                    image={libraryIllustration}
                    large
                    className="flex-1 justify-center"
                    title="You have not borrowed any books yet"
                    action={
                        <Link to="/student/books" className="btn btn-primary btn-lg">
                            Begin borrowing
                        </Link>
                    }
                >
                    {description}
                </EmptyState>
            ) : (
                <div className="flex flex-col gap-8">
                    <section aria-label="Summary" className="grid grid-cols-2 gap-3 sm:gap-4 lg:grid-cols-4">
                        <StatCard
                            label="Balance due"
                            value={amount.format(accruing)}
                            hint={overdue.length > 0 ? 'Still growing while a book is overdue' : owed > 0 ? 'Unpaid penalty fees' : 'Nothing overdue'}
                            icon={<BanknotesIcon />}
                            tone={accruing > 0 ? 'error' : 'primary'}
                        />
                        <StatCard
                            label="Books on loan"
                            value={open.length}
                            hint={open.length === 1 ? '1 book out' : `${open.length} books out`}
                            icon={<LoanIcon />}
                        />
                        <StatCard
                            label="Overdue now"
                            value={overdue.length}
                            hint={overdue.length > 0 ? 'Return them soon' : 'All on time'}
                            icon={<WarningIcon />}
                            tone={overdue.length > 0 ? 'warning' : 'success'}
                        />
                        <StatCard
                            label="Penalties on returned books"
                            value={amount.format(charged)}
                            hint={`${lateReturns.length} late ${lateReturns.length === 1 ? 'return' : 'returns'}`}
                            icon={<ReceiptIcon />}
                            tone={charged > 0 ? 'error' : 'primary'}
                        />
                    </section>

                    <section className="flex flex-col gap-3">
                        {/* One line that scrolls sideways on a narrow screen, instead of wrapping. */}
                        <div role="tablist" className="tabs tabs-border flex-nowrap overflow-x-auto border-b border-base-300" aria-label="Loans">
                            <button
                                role="tab"
                                id="loans-tab-open"
                                aria-selected={tab === 'open'}
                                aria-controls="loans-panel"
                                className={`tab shrink-0 gap-2 whitespace-nowrap ${tab === 'open' ? 'tab-active' : ''}`}
                                onClick={() => setTab('open')}
                            >
                                <LoanIcon className="size-5" />
                                On loan now
                                <span className="badge badge-sm">{open.length}</span>
                            </button>
                            <button
                                role="tab"
                                id="loans-tab-returned"
                                aria-selected={tab === 'returned'}
                                aria-controls="loans-panel"
                                className={`tab shrink-0 gap-2 whitespace-nowrap ${tab === 'returned' ? 'tab-active' : ''}`}
                                onClick={() => setTab('returned')}
                            >
                                <CheckCircleIcon className="size-5" />
                                Returned
                                <span className="badge badge-sm">{returned.length}</span>
                            </button>
                        </div>

                        <div id="loans-panel" role="tabpanel" aria-labelledby={`loans-tab-${tab}`}>
                            {tab === 'open' ? (
                                open.length === 0 ? (
                                    <EmptyState image={libraryIllustration} title="You have no books on loan right now">
                                        Find one under "Find a book" and reserve it; it will show up here once you collect it.
                                    </EmptyState>
                                ) : (
                                    <LoanTable key="open" showReturned={false} />
                                )
                            ) : returned.length === 0 ? (
                                <EmptyState image={studyingIllustration} title="You have not returned any books yet">
                                    Books you bring back, and any penalty, are listed here.
                                </EmptyState>
                            ) : (
                                <LoanTable key="returned" showReturned />
                            )}
                        </div>
                    </section>

                    <section className="flex flex-col gap-3" aria-labelledby="penalty-fees-heading">
                        <h2 id="penalty-fees-heading" className="text-lg font-bold">
                            Penalty fees
                        </h2>
                        <DataTable
                            source={feeSource}
                            columns={feeColumns}
                            filters={feeFilters}
                            searchPlaceholder="Search fees..."
                            emptyMessage="You have no penalty fees."
                            label="your penalty fees"
                            initialPageSize={5}
                            pageSizeOptions={[5, 10, 20]}
                        />
                    </section>
                </div>
            )}
        </Page>
    );
}

/** The page's shape while the loans load: the four summary cards, the tab bar and a few table rows. */
function LoansSkeleton() {
    return (
        <div className="flex flex-col gap-8" role="status" aria-label="Loading your loans">
            <div className="grid grid-cols-2 gap-3 sm:gap-4 lg:grid-cols-4">
                {Array.from({ length: 4 }, (_, i) => (
                    <StatCardSkeleton key={i} />
                ))}
            </div>
            <div className="flex flex-col gap-3" aria-hidden="true">
                <div className="flex gap-6 border-b border-base-300 pb-3">
                    <div className="skeleton h-5 w-32" />
                    <div className="skeleton h-5 w-24" />
                </div>
                <div className="skeleton h-10 w-full sm:max-w-sm" />
                <div className="flex flex-col gap-2 rounded-box border border-base-300 bg-base-100 p-4">
                    {Array.from({ length: 4 }, (_, i) => (
                        <div key={i} className="skeleton h-5 w-full" />
                    ))}
                </div>
            </div>
        </div>
    );
}

function sum(loans: Borrowing[]) {
    return loans.reduce((total, loan) => total + loan.penaltyAmount, 0);
}

const helper = createDataTableColumnHelper<Borrowing>();

// Kept at module scope so the table gets stable columns.
const bookColumn = helper.accessor('bookTitle', { header: 'Book' });
const borrowedColumn = helper.accessor('borrowedAtUtc', { header: 'Borrowed', cell: info => formatDay(info.getValue()) });
const dueColumn = helper.accessor('dueAtUtc', {
    header: 'Due',
    cell: info => (
        <span className={info.row.original.isOverdue && !info.row.original.returnedAtUtc ? 'font-semibold text-error' : ''}>
            {formatDay(info.getValue())}
        </span>
    ),
});
const returnedColumn = helper.accessor(loan => loan.returnedAtUtc ?? '', {
    id: 'returnedAtUtc',
    header: 'Returned',
    cell: info => (info.getValue() ? formatDay(info.getValue()) : ''),
});
const daysLateColumn = helper.accessor('overdueDays', { header: 'Days late' });
const penaltyColumn = helper.accessor('penaltyAmount', { header: 'Penalty', cell: info => amount.format(info.getValue()) });

const onLoanColumns = helper.columns([bookColumn, borrowedColumn, dueColumn, daysLateColumn, penaltyColumn]);
const returnedColumns = helper.columns([bookColumn, borrowedColumn, dueColumn, returnedColumn, daysLateColumn, penaltyColumn]);

function LoanTable({ showReturned }: { showReturned: boolean }) {
    return (
        <DataTable
            source={loanSource(showReturned)}
            columns={showReturned ? returnedColumns : onLoanColumns}
            filters={showReturned ? returnedFilters : openFilters}
            searchPlaceholder="Search books..."
            label="your loans"
            initialPageSize={5}
            pageSizeOptions={[5, 10, 20]}
        />
    );
}
