/** A group of dashboard cards. `id` is also the anchor the jump labels point at. */
export interface Category {
    id: string;
    title: string;
    tone: 'warning' | 'info' | 'accent' | 'neutral';
}

/** The dashboard's categories: each labels a group of cards, and the long ones can be jumped to from the top. */
export const categories = {
    attention: { id: 'attention', title: 'Needs your attention', tone: 'warning' },
    today: { id: 'today', title: 'Today and coming up', tone: 'info' },
    trends: { id: 'trends', title: 'Borrowing trends', tone: 'accent' },
    collection: { id: 'collection', title: 'Collection', tone: 'neutral' },
} as const satisfies Record<string, Category>;
