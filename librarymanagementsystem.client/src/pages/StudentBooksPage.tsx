import { lazy, Suspense, useMemo, useState } from 'react';
import { Link } from 'react-router';
import { BookCover } from '../components/books/BookCover.tsx';
import { CheckList } from '../components/books/CheckList.tsx';
import { useBookFilters } from '../components/books/useBookFilters.ts';
import { Page } from '../components/layout/Page.tsx';
import { Modal } from '../components/ui/Modal.tsx';
import type { FindTarget, WalkRequest } from '../components/library-map/StudentLibraryView.tsx';
import { BookStatus, bookHooks, genreHooks, rowLabel } from '../api/resources.ts';
import type { Book } from '../api/resources.ts';
import { useReserveBook } from '../api/bookReservations.ts';
import { getErrorMessage } from '../lib/api.ts';

// What a reader needs to know, in plain words (a lost or damaged copy is simply not available).
const statusLabel: Record<BookStatus, string> = {
    [BookStatus.Available]: 'Available now',
    [BookStatus.Borrowed]: 'On loan',
    [BookStatus.Reserved]: 'Reserved',
    [BookStatus.Lost]: 'Unavailable',
    [BookStatus.Damaged]: 'Unavailable',
    [BookStatus.ReturnPending]: 'Being returned',
};

const statusBadge: Record<BookStatus, string> = {
    [BookStatus.Available]: 'badge-success',
    [BookStatus.Borrowed]: 'badge-warning',
    [BookStatus.Reserved]: 'badge-info',
    [BookStatus.Lost]: 'badge-neutral',
    [BookStatus.Damaged]: 'badge-neutral',
    [BookStatus.ReturnPending]: 'badge-secondary',
};

// The 3D scene is heavy, so it loads only when someone asks for the way to something.
const StudentLibraryView = lazy(() =>
    import('../components/library-map/StudentLibraryView.tsx').then(module => ({
        default: module.StudentLibraryView,
    })),
);

export function StudentBooksPage() {
    const books = bookHooks.useList();
    const genres = genreHooks.useList().data;

    const filters = useBookFilters(books.data, genres);
    const { visible } = filters;
    const [selectedId, setSelectedId] = useState<string | null>(null);
    const [walkRequest, setWalkRequest] = useState<WalkRequest | null>(null);
    const reserve = useReserveBook();
    const [reserved, setReserved] = useState<string>();
    const [reserveError, setReserveError] = useState<string>();

    // What the 3D view shows the way to.
    const target = useMemo<FindTarget | null>(() => {
        const book = (books.data ?? []).find(b => b.id === selectedId);
        return book ? { kind: 'book', book } : null;
    }, [selectedId, books.data]);

    // The way is shown in a dialog over the list; with a walk request it starts walking straight away.
    const showTheWay = (id: string) => {
        setSelectedId(id);
        setWalkRequest(null);
    };

    // Same, and then walks the route through the library in first person.
    const walkThere = (id: string) => {
        setSelectedId(id);
        setWalkRequest({ targetId: id, id: 1 });
    };

    const closeWay = () => {
        setSelectedId(null);
        setWalkRequest(null);
    };

    const reserveBook = (book: Book) => {
        setReserved(undefined);
        setReserveError(undefined);
        reserve.mutate(book.id, {
            onSuccess: () => setReserved(book.title),
            onError: error => setReserveError(getErrorMessage(error)),
        });
    };

    const availableCount = (books.data ?? []).filter(book => book.status === BookStatus.Available).length;

    return (
        <div className="flex flex-1 flex-col lg:flex-row">
            {/* Only a dividing line around it: beside the books on a wide screen, above them on a narrow one. */}
            <aside aria-label="Filters" className="border-b border-base-content/15 bg-base-200 p-4 lg:w-64 lg:shrink-0 lg:border-r lg:border-b-0 lg:px-6 lg:py-8">
                <div className="flex flex-col gap-6 lg:sticky lg:top-20 lg:max-h-[calc(100vh-6rem)] lg:overflow-y-auto">
                    <CheckList
                        title="Categories"
                        options={filters.genreOptions}
                        ticked={filters.genreIds}
                        onToggle={id => filters.toggle('category', id)}
                        onClear={() => filters.clear('category')}
                        // On a phone the lists sit above the books, so they scroll in short boxes instead of pushing them away.
                        listClassName="max-h-32 lg:max-h-none lg:overflow-visible"
                    />
                    <label className="flex cursor-pointer items-center gap-3 border-y border-base-content/15 py-3 text-sm">
                        <input
                            type="checkbox"
                            className="toggle toggle-sm toggle-success"
                            checked={filters.availableOnly}
                            onChange={event => filters.setAvailableOnly(event.target.checked)}
                        />
                        Only books I can borrow now
                    </label>
                    <CheckList
                        title="Authors"
                        options={filters.authorOptions}
                        ticked={filters.authorIds}
                        onToggle={id => filters.toggle('author', id)}
                        onClear={() => filters.clear('author')}
                        searchPlaceholder="Search authors..."
                        listClassName="max-h-32 lg:max-h-80"
                    />
                </div>
            </aside>
            <div className="flex min-w-0 flex-1 flex-col">
                <Page
                    title="Find a book"
                    description={
                        books.data
                            ? `${availableCount} of ${books.data.length} books are on the shelves and ready to borrow.`
                            : 'Search the catalogue and see what is available.'
                    }
                >
                    {reserved && (
                        <div role="status" className="alert alert-success alert-soft">
                            '{reserved}' is reserved for you.{' '}
                            <Link to="/student/my-books" className="link font-semibold">
                                See my books
                            </Link>
                        </div>
                    )}
                    {reserveError && (
                        <div role="alert" className="alert alert-error alert-soft">
                            {reserveError}
                        </div>
                    )}

                    <div className="flex min-w-0 flex-col gap-4">
                        <div>
                            <input
                                type="search"
                                className="input w-full sm:w-80"
                                placeholder="Search by title, author or ISBN..."
                                value={filters.search}
                                onChange={event => filters.setSearch(event.target.value)}
                                aria-label="Search books"
                            />
                        </div>

                        {books.isError ? (
                            <div role="alert" className="alert alert-error alert-soft">
                                Could not load the books: {getErrorMessage(books.error)}
                            </div>
                        ) : books.isLoading ? (
                            <div className="flex justify-center p-10">
                                <span className="loading loading-spinner loading-lg" />
                            </div>
                        ) : visible.length === 0 ? (
                            <p className="p-6 text-center opacity-70">
                                No books match.
                                {filters.availableOnly ? ' Turn off "Only books I can borrow now" to see every title.' : ''}
                            </p>
                        ) : (
                            <ul className="grid grid-cols-2 gap-x-5 gap-y-8 md:grid-cols-3 xl:grid-cols-4 2xl:grid-cols-5">
                                {visible.map(book => (
                                    <li key={book.id}>
                                        <BookTile
                                            book={book}
                                            selected={book.id === selectedId}
                                            onShowTheWay={() => showTheWay(book.id)}
                                            onWalkThere={() => walkThere(book.id)}
                                            onReserve={() => reserveBook(book)}
                                            reserving={reserve.isPending && reserve.variables === book.id}
                                        />
                                    </li>
                                ))}
                            </ul>
                        )}
                    </div>

                    <Modal open={target !== null} title="Find your way" onClose={closeWay} className="max-w-3xl scale-none! translate-none!">
                        <Suspense
                            fallback={
                                <div className="flex h-80 items-center justify-center">
                                    <span className="loading loading-spinner loading-lg" />
                                </div>
                            }
                        >
                            <StudentLibraryView books={books.data ?? []} target={target} onClearSelection={closeWay} walkRequest={walkRequest} />
                        </Suspense>
                    </Modal>
                </Page>
            </div>
        </div>
    );
}

interface BookTileProps {
    book: Book;
    selected: boolean;
    onShowTheWay: () => void;
    onWalkThere: () => void;
    onReserve: () => void;
    reserving: boolean;
}

/** One book as a shop shows a product: the cover on a gray tile, then its title and details underneath. */
function BookTile({ book, selected, onShowTheWay, onWalkThere, onReserve, reserving }: BookTileProps) {
    const authors = book.authors.map(author => author.name).join(', ');
    const shelved = book.rows.length > 0;

    return (
        <article className="flex h-full flex-col gap-2">
            <div className={`bg-base-200 px-4 py-6 ${selected ? 'ring-2 ring-primary' : ''}`}>
                <BookCover book={book} className="mx-auto w-3/5" />
            </div>

            <div>
                <h2 className="font-semibold">{book.title}</h2>
                <p className="text-sm opacity-70">
                    {authors || 'Unknown author'} · {book.genreName}
                </p>
            </div>
            <span className={`badge ${statusBadge[book.status]}`}>{statusLabel[book.status]}</span>

            <div className="text-sm">
                {book.status === BookStatus.Available && shelved ? (
                    <>
                        <div className="text-xs font-semibold uppercase opacity-60">Find it at</div>
                        <ul>
                            {book.rows.map(row => (
                                <li key={row.id}>{rowLabel(row)}</li>
                            ))}
                        </ul>
                    </>
                ) : book.status === BookStatus.Available ? (
                    <span className="opacity-70">Not on a shelf right now. Ask at the librarian's desk.</span>
                ) : (
                    <span className="opacity-70">Not on the shelf at the moment.</span>
                )}
            </div>

            {book.status === BookStatus.Available && (
                // Pushed to the bottom, so the buttons line up across a row of titles of different lengths.
                <div className="mt-auto flex flex-col gap-2 pt-1">
                    <button type="button" className="btn btn-primary btn-sm" disabled={reserving} onClick={onReserve}>
                        Reserve
                    </button>
                    {shelved && (
                        <div className="flex flex-wrap gap-2">
                            <button type="button" className="btn btn-outline btn-sm grow whitespace-nowrap" onClick={onShowTheWay}>
                                {selected ? 'Showing the way' : 'Show me the way'}
                            </button>
                            <button type="button" className="btn btn-outline btn-secondary btn-sm grow whitespace-nowrap" onClick={onWalkThere}>
                                Walk there
                            </button>
                        </div>
                    )}
                </div>
            )}
        </article>
    );
}
