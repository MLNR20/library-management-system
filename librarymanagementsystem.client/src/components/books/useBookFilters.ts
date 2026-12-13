import { useMemo, useState } from 'react';
import { BookStatus } from '../../api/resources.ts';
import type { Book, Genre } from '../../api/resources.ts';
import { bookMatchesSearch } from '../../lib/bookSearch.ts';
import { countBooks, filterBooks, toggleFilter } from '../../services/bookFilterService.ts';
import type { BookFilter, BookFilterKind } from '../../services/bookFilterService.ts';

/** One line of a checklist, with how many books ticking it would give. */
export interface FilterOption {
    id: string;
    name: string;
    count: number;
}

/**
 * The state behind "Find a book": the search box, the availability switch and the ticked categories and authors. The
 * filtering itself is done by the book filter service.
 */
export function useBookFilters(books: Book[] | undefined, genres: Genre[] | undefined) {
    const [search, setSearch] = useState('');
    const [availableOnly, setAvailableOnly] = useState(true);
    const [filters, setFilters] = useState<BookFilter[]>([]);

    const results = useMemo(() => {
        const all = books ?? [];
        const matching = all.filter(
            book => bookMatchesSearch(book, search) && (!availableOnly || book.status === BookStatus.Available),
        );
        const categoryCounts = countBooks(matching, filters, 'category');
        const authorCounts = countBooks(matching, filters, 'author');
        const ticked = (kind: BookFilterKind) => filters.filter(filter => filter.kind === kind).map(filter => filter.id);
        const genreIds = ticked('category');
        const authorIds = ticked('author');
        // Everyone who wrote a book here; those with nothing to show are dropped unless ticked, so they can be unticked.
        const authorNames = new Map(all.flatMap(book => book.authors.map(author => [author.id, author.name] as const)));

        return {
            visible: filterBooks(matching, filters),
            genreIds,
            authorIds,
            genreOptions: (genres ?? []).map(genre => ({ id: genre.id, name: genre.name, count: categoryCounts.get(genre.id) ?? 0 })),
            authorOptions: [...authorNames]
                .map(([id, name]) => ({ id, name, count: authorCounts.get(id) ?? 0 }))
                .filter(author => author.count > 0 || authorIds.includes(author.id))
                .sort((a, b) => a.name.localeCompare(b.name)),
        };
    }, [books, genres, search, availableOnly, filters]);

    const toggle = (kind: BookFilterKind, id: string) => setFilters(current => toggleFilter(current, { kind, id }));
    const clear = (kind: BookFilterKind) => setFilters(current => current.filter(filter => filter.kind !== kind));

    return { ...results, search, setSearch, availableOnly, setAvailableOnly, toggle, clear };
}
