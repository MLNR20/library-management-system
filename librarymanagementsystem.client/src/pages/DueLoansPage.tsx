import { DueStatCards } from '../components/dashboard/DueStatCards.tsx';
import { Page } from '../components/layout/Page.tsx';
import { EmptyState } from '../components/ui/EmptyState.tsx';
import libraryIllustration from '../assets/illustrations/library-bro.svg';
import { formatDay } from '../api/bookReservations.ts';
import type { Borrowing } from '../api/borrowings.ts';
import { useDueLoans } from '../api/loanInsights.ts';
import { getErrorMessage } from '../lib/api.ts';

interface LoanTableProps {
    title: string;
    description: string;
    badgeClass: string;
    emptyMessage: string;
    loans: Borrowing[];
    /** Adds how late each loan is and what it has cost so far. */
    late?: boolean;
}

/** The borrower sits under the book's title, which keeps the table within a phone's width. */
function LoanTable({ title, description, badgeClass, emptyMessage, loans, late = false }: LoanTableProps) {
    return (
        <section className="card card-border min-w-0 border-base-content/15 bg-base-100">
            <div className="card-body">
                <h2 className="card-title text-base">
                    {title}
                    <span className={`badge ${badgeClass}`}>{loans.length}</span>
                </h2>
                <p className="grow-0 text-sm opacity-70">{description}</p>

                {loans.length === 0 ? (
                    <p className="py-4 text-center text-sm opacity-60">{emptyMessage}</p>
                ) : (
                    <div className="overflow-x-auto">
                        <table className="table table-sm">
                            <thead>
                                <tr>
                                    <th>Book and reader</th>
                                    <th className={late ? 'hidden sm:table-cell' : ''}>Due</th>
                                    {late && <th className="text-right">Days late</th>}
                                    {late && <th className="text-right">Penalty</th>}
                                </tr>
                            </thead>
                            <tbody>
                                {loans.map(loan => (
                                    <tr key={loan.id}>
                                        <td>
                                            {loan.bookTitle}
                                            <div className="text-xs opacity-60">
                                                {loan.userName}
                                                {/* A late loan has four columns; on a phone its due date moves here. */}
                                                {late && <span className="sm:hidden"> · due {formatDay(loan.dueAtUtc)}</span>}
                                            </div>
                                        </td>
                                        <td className={`whitespace-nowrap ${late ? 'hidden sm:table-cell' : ''}`}>{formatDay(loan.dueAtUtc)}</td>
                                        {late && <td className="text-right">{loan.overdueDays}</td>}
                                        {late && <td className="text-right">{loan.penaltyAmount.toFixed(2)}</td>}
                                    </tr>
                                ))}
                            </tbody>
                        </table>
                    </div>
                )}
            </div>
        </section>
    );
}

const description = 'Books that are late, and books that must come back in the next few days.';

/** Librarians and administrators see which readers to chase and which to remind. */
export function DueLoansPage() {
    const due = useDueLoans();

    // With nothing late and nothing due soon, the empty state introduces the page itself, so the header and the
    // all-zero summary cards are not shown.
    const isEmpty = !due.isError && !!due.data && due.data.overdue.length === 0 && due.data.dueSoon.length === 0;

    return (
        <Page title="Due & overdue" description={isEmpty ? undefined : description} hideHeader={isEmpty}>
            {!isEmpty && (
                <div className="mb-4 grid grid-cols-1 gap-4 sm:grid-cols-2">
                    <DueStatCards />
                </div>
            )}

            {due.isError ? (
                <div role="alert" className="alert alert-error alert-soft">
                    Could not load the loans: {getErrorMessage(due.error)}
                </div>
            ) : !due.data ? (
                <span className="loading loading-spinner" />
            ) : isEmpty ? (
                <EmptyState image={libraryIllustration} large className="flex-1 justify-center" title="No loans are overdue or due soon">
                    {description} Nothing is late, and nothing needs to come back in the next {due.data.dueSoonDays}{' '}
                    {due.data.dueSoonDays === 1 ? 'day' : 'days'}.
                </EmptyState>
            ) : (
                <div className="grid grid-cols-1 items-start gap-4 xl:grid-cols-2">
                    <LoanTable
                        title="Overdue"
                        description="Past the due date and not brought back. The longest overdue is first."
                        badgeClass="badge-error"
                        emptyMessage="No loans are overdue."
                        loans={due.data.overdue}
                        late
                    />
                    <LoanTable
                        title="Due soon"
                        description={`Due within the next ${due.data.dueSoonDays} ${due.data.dueSoonDays === 1 ? 'day' : 'days'}.`}
                        badgeClass="badge-warning"
                        emptyMessage="Nothing is due soon."
                        loans={due.data.dueSoon}
                    />
                </div>
            )}
        </Page>
    );
}
