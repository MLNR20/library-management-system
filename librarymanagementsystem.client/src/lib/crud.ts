import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from './api.ts';

export interface CrudHooks<TDto, TRequest> {
    resource: string;
    useList: () => ReturnType<typeof useQuery<TDto[]>>;
    useCreate: () => ReturnType<typeof useMutation<TDto, Error, TRequest>>;
    useUpdate: () => ReturnType<typeof useMutation<TDto, Error, { id: string; body: TRequest }>>;
    useRemove: () => ReturnType<typeof useMutation<void, Error, string>>;
}

/**
 * Query + mutation hooks for a REST resource served at `/api/v1/{resource}`.
 * `compare` reorders the list for a resource whose order from the server reads wrongly.
 */
export function createCrudHooks<TDto, TRequest>(resource: string, compare?: (a: TDto, b: TDto) => number): CrudHooks<TDto, TRequest> {
    const listKey = [resource] as const;
    // Kept out of the hook so that it is stable, and the sorted list is only rebuilt when the data changes.
    const select = compare && ((items: TDto[]) => [...items].sort(compare));

    function useList() {
        return useQuery({
            queryKey: listKey,
            queryFn: async () => (await api.get<TDto[]>(`/${resource}`)).data,
            select,
        });
    }

    function useInvalidatingMutation<TVars, TResult>(fn: (vars: TVars) => Promise<TResult>) {
        const queryClient = useQueryClient();
        return useMutation<TResult, Error, TVars>({
            mutationFn: fn,
            // Genres/authors feed the book list (names), so refresh everything that may show them. After a failure too:
            // a change refused because someone else got there first means what is on screen is out of date.
            onSettled: () => queryClient.invalidateQueries(),
        });
    }

    return {
        resource,
        useList,
        useCreate: () =>
            useInvalidatingMutation(async (body: TRequest) => (await api.post<TDto>(`/${resource}`, body)).data),
        useUpdate: () =>
            useInvalidatingMutation(
                async ({ id, body }: { id: string; body: TRequest }) => (await api.put<TDto>(`/${resource}/${id}`, body)).data,
            ),
        useRemove: () =>
            useInvalidatingMutation(async (id: string) => {
                await api.delete(`/${resource}/${id}`);
            }),
    };
}
