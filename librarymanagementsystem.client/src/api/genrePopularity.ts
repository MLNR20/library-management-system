import { useQuery } from '@tanstack/react-query';
import { api } from '../lib/api.ts';

export interface GenrePopularity {
    genreId: string;
    genreName: string;
    /** Every loan of the genre's books, returned or not. */
    borrowCount: number;
}

export const genrePopularityKey = ['genre-popularity'] as const;

/** Genres ranked by how often their books are borrowed, most borrowed first. Staff only. */
export function useGenrePopularity() {
    return useQuery({
        queryKey: genrePopularityKey,
        queryFn: async () => (await api.get<GenrePopularity[]>('/genres/popularity')).data,
    });
}
