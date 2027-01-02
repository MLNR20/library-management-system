import {
    columnFilteringFeature,
    createColumnHelper,
    globalFilteringFeature,
    rowPaginationFeature,
    rowSortingFeature,
    tableFeatures,
} from '@tanstack/react-table';
import type { ColumnDef, RowData } from '@tanstack/react-table';

// Keep at module scope: the table needs a stable feature set.
export const dataTableFeatures = tableFeatures({
    columnFilteringFeature,
    globalFilteringFeature,
    rowSortingFeature,
    rowPaginationFeature,
});

export type DataTableColumn<TData extends RowData> = ColumnDef<typeof dataTableFeatures, TData>;

export function createDataTableColumnHelper<TData extends RowData>() {
    return createColumnHelper<typeof dataTableFeatures, TData>();
}

export interface DataTableFilter {
    /** The query parameter the paged endpoint filters by. */
    id: string;
    label: string;
    options: { label: string; value: string }[];
}
