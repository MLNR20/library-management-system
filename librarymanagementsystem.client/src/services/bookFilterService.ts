import type { Book } from '../api/resources.ts';

export type BookFilterKind = 'category' | 'author';

/** One ticked line of a checklist: a category (genre) or an author. */
export interface BookFilter {
    kind: BookFilterKind;
    id: string;
}

/** How each kind of filter decides whether a book passes it. A new kind of checklist only needs a line here. */
const matchers: Record<BookFilterKind, (book: Book, id: string) => boolean> = {
    category: (book, id) => book.genreId === id,
    author: (book, id) => book.authors.some(author => author.id === id),
};

const idsOf: Record<BookFilterKind, (book: Book) => string[]> = {
    category: book => [book.genreId],
    author: book => book.authors.map(author => author.id),
};

/**
 * The books that pass a list of filters. Filters of the same kind widen the result (this category or that one), and
 * different kinds narrow each other (one of these categories and by one of these authors). No filters passes everything.
 */
export function filterBooks(books: Book[], filters: BookFilter[]): Book[] {
    const kinds = [...new Set(filters.map(filter => filter.kind))];
    return books.filter(book =>
        kinds.every(kind => filters.some(filter => filter.kind === kind && matchers[kind](book, filter.id))),
    );
}

/**
 * For one checklist, how many books each of its lines would show, by id. The other checklists' ticks apply and its own do
 * not, so a count never drops to zero only because a neighbouring line is ticked.
 */
export function countBooks(books: Book[], filters: BookFilter[], kind: BookFilterKind): Map<string, number> {
    const counts = new Map<string, number>();
    for (const book of filterBooks(books, filters.filter(filter => filter.kind !== kind))) {
        for (const id of idsOf[kind](book)) counts.set(id, (counts.get(id) ?? 0) + 1);
    }
    return counts;
}

/** The list with the filter added, or taken out if it was already there. */
export function toggleFilter(filters: BookFilter[], toggled: BookFilter): BookFilter[] {
    const same = (filter: BookFilter) => filter.kind === toggled.kind && filter.id === toggled.id;
    return filters.some(same) ? filters.filter(filter => !same(filter)) : [...filters, toggled];
}
