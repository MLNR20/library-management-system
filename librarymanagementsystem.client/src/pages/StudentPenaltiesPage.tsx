import { Link } from 'react-router';
import { penaltyFeePages, PenaltyFeeStatus, usePenaltyFees } from '../api/penalties.ts';
import { DataTable } from '../components/data-table/DataTable.tsx';
import { Page } from '../components/layout/Page.tsx';
import { feeColumns, feeStatusFilter } from '../components/penalties/penaltyColumns.tsx';
import { StatCard, StatCardSkeleton } from '../components/ui/Card.tsx';
import { BanknotesIcon, CheckCircleIcon, WarningIcon } from '../components/ui/icons.tsx';
import { getErrorMessage } from '../lib/api.ts';

const filters = [feeStatusFilter];
const source = penaltyFeePages(true);
const amount = new Intl.NumberFormat(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 });

/** The reader's fees for lost or damaged books. Late-return penalties are on the loan balance page. */
export function StudentPenaltiesPage() {
    const fees = usePenaltyFees(true);
    const unpaid = (fees.data ?? []).filter(fee => fee.status === PenaltyFeeStatus.Unpaid);
    const cleared = (fees.data ?? []).length - unpaid.length;
    const owed = unpaid.reduce((total, fee) => total + fee.penaltyAmount, 0);

    return (
        <Page title="Lost & damaged book fees" description="What you have been charged for books that were lost or damaged.">
            {fees.isError ? (
                <div role="alert" className="alert alert-error alert-soft">
                    Could not load your penalty fees: {getErrorMessage(fees.error)}
                </div>
            ) : (
                <div className="flex flex-col gap-6">
                    <section aria-label="Summary" className="grid grid-cols-1 gap-3 sm:grid-cols-3 sm:gap-4">
                        {fees.isLoading ? (
                            Array.from({ length: 3 }, (_, i) => <StatCardSkeleton key={i} />)
                        ) : (
                            <>
                                <StatCard
                                    label="Unpaid"
                                    value={amount.format(owed)}
                                    hint={owed > 0 ? 'Clear it to borrow again' : 'Nothing to pay'}
                                    icon={<BanknotesIcon />}
                                    tone={owed > 0 ? 'error' : 'success'}
                                />
                                <StatCard
                                    label="Unpaid fees"
                                    value={unpaid.length}
                                    hint={unpaid.length === 1 ? '1 book' : `${unpaid.length} books`}
                                    icon={<WarningIcon />}
                                    tone={unpaid.length > 0 ? 'warning' : 'primary'}
                                />
                                <StatCard label="Cleared fees" value={cleared} hint="Paid or waived" icon={<CheckCircleIcon />} />
                            </>
                        )}
                    </section>

                    {owed > 0 && (
                        <div role="status" className="alert alert-warning alert-soft">
                            You cannot reserve or borrow books until a librarian has cleared these fees.
                        </div>
                    )}

                    <DataTable
                        source={source}
                        columns={feeColumns}
                        filters={filters}
                        searchPlaceholder="Search fees..."
                        emptyMessage="You have no fees for lost or damaged books."
                        label="your penalty fees"
                    />

                    <p className="text-sm opacity-70">
                        Penalties for returning a book late are on your{' '}
                        <Link to="/student/loans" className="link link-primary">
                            loan balance
                        </Link>
                        .
                    </p>
                </div>
            )}
        </Page>
    );
}
