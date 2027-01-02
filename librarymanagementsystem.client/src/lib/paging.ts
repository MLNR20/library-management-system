// Mirrors Dtos/Paging in LibraryManagementSystem.Server.
export interface PagedResult<T> {
    items: T[];
    total: number;
    /** 1-based. */
    page: number;
    pageSize: number;
}
