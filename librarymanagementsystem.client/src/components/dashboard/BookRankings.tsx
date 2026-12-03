import { useBookRankings } from '../../api/dashboard.ts';
import { QueueCard } from './QueueCard.tsx';

const month = new Intl.DateTimeFormat(undefined, { month: 'short', year: 'numeric' });

/** Which books are in demand (buy another copy) and which have never left the shelf (promote or retire them). */
export function BookRankings() {
    const rankings = useBookRankings();
    const most = rankings.data?.mostBorrowed ?? [];
    const idle = rankings.data?.neverBorrowed ?? [];

    return (
        <>
            <QueueCard
                title="Most borrowed books"
                description="By number of loans, all time."
                query={rankings}
                empty={most.length === 0}
                emptyMessage="No books have been borrowed yet."
            >
                <table className="table table-sm">
                    <thead>
                        <tr>
                            <th>Book</th>
                            <th className="text-right">Loans</th>
                        </tr>
                    </thead>
                    <tbody>
                        {most.map(book => (
                            <tr key={book.bookId}>
                                <td>{book.title}</td>
                                <td className="text-right">{book.borrowCount}</td>
                            </tr>
                        ))}
                    </tbody>
                </table>
            </QueueCard>

            <QueueCard
                title="Never borrowed"
                description="The ones held longest are listed."
                count={rankings.data?.neverBorrowedCount}
                badgeClass="badge-neutral"
                query={rankings}
                empty={idle.length === 0}
                emptyMessage="Every book has been borrowed at least once."
            >
                <table className="table table-sm">
                    <thead>
                        <tr>
                            <th>Book</th>
                            <th>Acquired</th>
                        </tr>
                    </thead>
                    <tbody>
                        {idle.map(book => (
                            <tr key={book.bookId}>
                                <td>{book.title}</td>
                                <td className="whitespace-nowrap">{month.format(new Date(`${book.dateAcquired}T00:00`))}</td>
                            </tr>
                        ))}
                    </tbody>
                </table>
            </QueueCard>
        </>
    );
}
