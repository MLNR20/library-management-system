import { keepPreviousData, useQuery } from '@tanstack/react-query';
import type { ColumnFiltersState, PaginationState, SortingState } from '@tanstack/react-table';
import { api } from '../../lib/api.ts';
import type { PagedResult } from '../../lib/paging.ts';

export interface DataTableSource {
    /** What the rows are, so that whatever invalidates the full list refreshes the pages too. */
    queryKey: readonly unknown[];
    /** The paged endpoint, such as `/books/page`. */
    url: string;
    /** Sent with every request, for a table that shows only some of the rows. */
    params?: Record<string, string | boolean>;
    refetchInterval?: number;
}

interface TableRequest {
    pagination: PaginationState;
    sorting: SortingState;
    search: string;
    /** Each id is the name of a query parameter the endpoint filters by. */
    filters: ColumnFiltersState;
}

/**
 * One page of a table's rows. The server searches, filters, sorts and pages; each combination is cached on its own, and
 * the old rows stay on screen while the new ones load.
 */
export function usePagedRows<TData>(source: DataTableSource, { pagination, sorting, search, filters }: TableRequest) {
    const params = {
        ...source.params,
        ...Object.fromEntries(filters.map(filter => [filter.id, filter.value as string])),
        page: pagination.pageIndex + 1,
        pageSize: pagination.pageSize,
        search: search.trim() || undefined,
        sort: sorting[0]?.id,
        desc: sorting[0]?.desc,
    };

    // Nothing is fetched ahead: the API allows each client only so many requests a minute.
    return useQuery({
        queryKey: [...source.queryKey, 'page', source.url, params],
        // The signal cancels a request that a newer search or page has replaced.
        queryFn: async ({ signal }) => (await api.get<PagedResult<TData>>(source.url, { params, signal })).data,
        placeholderData: keepPreviousData,
        refetchInterval: source.refetchInterval,
    });
}
