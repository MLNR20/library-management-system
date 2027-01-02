import { useTable } from '@tanstack/react-table';
import type { ColumnFiltersState, PaginationState, RowData, SortingState, Updater } from '@tanstack/react-table';
import { useCallback, useState } from 'react';
import { getErrorMessage } from '../../lib/api.ts';
import { SearchInput } from '../ui/SearchInput.tsx';
import { DataTablePagination } from './DataTablePagination.tsx';
import { dataTableFeatures } from './tableConfig.ts';
import type { DataTableColumn, DataTableFilter } from './tableConfig.ts';
import { usePagedRows } from './usePagedRows.ts';
import type { DataTableSource } from './usePagedRows.ts';

interface DataTableProps<TData extends RowData> {
    /** Where the rows come from, a page at a time. */
    source: DataTableSource;
    /** Keep this array referentially stable (module scope or useMemo). A sortable column's id is what the server sorts by. */
    columns: DataTableColumn<TData>[];
    filters?: DataTableFilter[];
    searchPlaceholder?: string;
    pageSizeOptions?: number[];
    initialPageSize?: number;
    emptyMessage?: string;
    /** Names the rows when they cannot be loaded: "Could not load {label}". */
    label?: string;
}

const emptyRows: never[] = [];

export function DataTable<TData extends RowData>({
    source,
    columns,
    filters = [],
    searchPlaceholder = 'Search...',
    pageSizeOptions = [5, 10, 20, 50],
    initialPageSize = 10,
    emptyMessage = 'No results found.',
    label = 'the list',
}: DataTableProps<TData>) {
    const [pagination, setPagination] = useState<PaginationState>({ pageIndex: 0, pageSize: initialPageSize });
    const [sorting, setSorting] = useState<SortingState>([]);
    const [globalFilter, setGlobalFilter] = useState('');
    const [columnFilters, setColumnFilters] = useState<ColumnFiltersState>([]);

    // A new search, filter or sort order starts again from the first page.
    const toFirstPage = useCallback(() => setPagination(current => ({ ...current, pageIndex: 0 })), []);
    const search = useCallback(
        (value: string) => {
            setGlobalFilter(value);
            toFirstPage();
        },
        [toFirstPage],
    );

    const query = usePagedRows<TData>(source, { pagination, sorting, search: globalFilter, filters: columnFilters });
    const total = query.data?.total;

    // Deleting the last row of the last page would leave it empty.
    if (total !== undefined && !query.isPlaceholderData && pagination.pageIndex > 0 && pagination.pageIndex * pagination.pageSize >= total) {
        setPagination({ ...pagination, pageIndex: Math.max(0, Math.ceil(total / pagination.pageSize) - 1) });
    }

    const table = useTable({
        features: dataTableFeatures,
        columns,
        data: query.data?.items ?? emptyRows,
        rowCount: total ?? 0,
        // The server has already done all three to the rows it sends.
        manualPagination: true,
        manualSorting: true,
        manualFiltering: true,
        enableMultiSort: false,
        state: { pagination, sorting, globalFilter, columnFilters },
        onPaginationChange: setPagination,
        onSortingChange: (updater: Updater<SortingState>) => {
            setSorting(updater);
            toFirstPage();
        },
        onColumnFiltersChange: (updater: Updater<ColumnFiltersState>) => {
            setColumnFilters(updater);
            toFirstPage();
        },
    });

    const setFilter = (id: string, value: string) =>
        table.setColumnFilters(current => [...current.filter(filter => filter.id !== id), ...(value ? [{ id, value }] : [])]);
    const hasActiveFilters = Boolean(globalFilter) || columnFilters.length > 0;
    const columnCount = table.getAllLeafColumns().length;

    return (
        <div className="flex flex-col gap-4">
            <div className="flex flex-col gap-3 sm:flex-row sm:items-center">
                <div className="sm:max-w-sm sm:flex-1">
                    <SearchInput value={globalFilter} onChange={search} placeholder={searchPlaceholder} />
                </div>
                {filters.map(filter => (
                    <select
                        key={filter.id}
                        className="select w-full sm:w-48"
                        aria-label={filter.label}
                        value={(columnFilters.find(active => active.id === filter.id)?.value as string | undefined) ?? ''}
                        onChange={e => setFilter(filter.id, e.target.value)}
                    >
                        <option value="">All {filter.label.toLowerCase()}</option>
                        {filter.options.map(option => (
                            <option key={option.value} value={option.value}>
                                {option.label}
                            </option>
                        ))}
                    </select>
                ))}
                {hasActiveFilters && (
                    <button
                        className="btn btn-ghost"
                        onClick={() => {
                            search('');
                            table.setColumnFilters([]);
                        }}
                    >
                        Clear filters
                    </button>
                )}
            </div>

            {query.isError && (
                <div role="alert" className="alert alert-error alert-soft">
                    <span>
                        Could not load {label}: {getErrorMessage(query.error)}
                    </span>
                    <button className="btn btn-sm" onClick={() => query.refetch()}>
                        Retry
                    </button>
                </div>
            )}

            {/* The calendars' border colour on the frame and on the row lines. */}
            {/* On phones each row becomes a card of labelled lines, and the header turns into a row of sort buttons. */}
            <div
                // Dimmed while the rows on screen are the previous ones.
                className={`overflow-x-auto rounded-box border border-base-content/15 bg-base-100 transition-opacity ${query.isPlaceholderData ? 'opacity-60' : ''}`}
                aria-busy={query.isFetching}
            >
                <table className="table max-sm:block [&_tr]:border-base-content/15">
                    {/* The same light gray as the calendars' weekday row. */}
                    <thead className="bg-base-200 max-sm:block">
                        {table.getHeaderGroups().map(group => (
                            <tr key={group.id} className="max-sm:flex max-sm:flex-wrap max-sm:gap-x-4 max-sm:gap-y-2 max-sm:px-3 max-sm:py-2">
                                {group.headers.map(header => {
                                    const canSort = header.column.getCanSort();
                                    const sorted = header.column.getIsSorted();
                                    return (
                                        <th
                                            key={header.id}
                                            className={canSort ? 'max-sm:p-0' : 'max-sm:hidden'}
                                            aria-sort={
                                                sorted === 'asc' ? 'ascending' : sorted === 'desc' ? 'descending' : undefined
                                            }
                                        >
                                            {header.isPlaceholder ? null : canSort ? (
                                                <button
                                                    className="flex cursor-pointer items-center gap-1 font-semibold select-none"
                                                    onClick={header.column.getToggleSortingHandler()}
                                                >
                                                    <table.FlexRender header={header} />
                                                    <span aria-hidden="true" className={sorted ? '' : 'opacity-30'}>
                                                        {sorted === 'asc' ? '▲' : sorted === 'desc' ? '▼' : '↕'}
                                                    </span>
                                                </button>
                                            ) : (
                                                <table.FlexRender header={header} />
                                            )}
                                        </th>
                                    );
                                })}
                            </tr>
                        ))}
                    </thead>
                    <tbody className="max-sm:block max-sm:[&_td]:block max-sm:[&_tr]:block">
                        {query.isPending ? (
                            Array.from({ length: Math.min(pagination.pageSize, 5) }, (_, i) => (
                                <tr key={i} aria-hidden="true">
                                    <td colSpan={columnCount}>
                                        <div className="skeleton h-5 w-full" />
                                    </td>
                                </tr>
                            ))
                        ) : query.isError && !query.data ? null : table.getRowModel().rows.length === 0 ? (
                            <tr>
                                <td colSpan={columnCount} className="py-10 text-center opacity-70">
                                    {hasActiveFilters ? 'No results match your search or filters.' : emptyMessage}
                                </td>
                            </tr>
                        ) : (
                            table.getRowModel().rows.map(row => (
                                <tr key={row.id} className="hover:bg-base-200 max-sm:py-2">
                                    {row.getAllCells().map(cell => {
                                        const header = cell.column.columnDef.header;
                                        return (
                                            <td
                                                key={cell.id}
                                                // Shown beside the value on phones, where there is no header above it.
                                                data-label={typeof header === 'string' ? header : undefined}
                                                className="max-sm:!flex max-sm:justify-between max-sm:gap-4 max-sm:px-3 max-sm:py-1 max-sm:before:shrink-0 max-sm:before:opacity-60 max-sm:before:content-[attr(data-label)]"
                                            >
                                                <div className="max-sm:ml-auto max-sm:min-w-0 max-sm:text-right">
                                                    <table.FlexRender cell={cell} />
                                                </div>
                                            </td>
                                        );
                                    })}
                                </tr>
                            ))
                        )}
                    </tbody>
                </table>
            </div>

            <DataTablePagination
                pageIndex={pagination.pageIndex}
                pageCount={table.getPageCount()}
                pageSize={pagination.pageSize}
                rowCount={table.getRowCount()}
                pageSizeOptions={pageSizeOptions}
                onFirst={() => table.firstPage()}
                onPrevious={() => table.previousPage()}
                onNext={() => table.nextPage()}
                onLast={() => table.lastPage()}
                onPageSizeChange={size => table.setPageSize(size)}
            />
        </div>
    );
}
