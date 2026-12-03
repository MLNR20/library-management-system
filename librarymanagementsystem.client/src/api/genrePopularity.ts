import { useQuery } from '@tanstack/react-query';
import { api } from '../lib/api.ts';

export interface GenrePopularity {
    genreId: string;
    genreName: string;
    /** Every loan of the genre's books, returned or not. */
    borrowCount: number;
}

export const genrePopularityKey = ['genre-popularity'] as const;

/** Genres ranked by how often their books are borrowed, most borrowed first; `days` counts only recent loans. Staff only. */
export function useGenrePopularity(days?: number) {
    return useQuery({
        queryKey: [...genrePopularityKey, days ?? 'all'],
        queryFn: async () => (await api.get<GenrePopularity[]>('/genres/popularity', { params: { days } })).data,
    });
}
