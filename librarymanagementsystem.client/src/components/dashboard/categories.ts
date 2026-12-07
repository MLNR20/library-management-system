/** A group of dashboard cards, shown as a heading or as a tab. */
export interface Category {
    id: string;
    title: string;
    tone: 'warning' | 'info' | 'accent' | 'neutral';
}

/** The dashboard's categories. */
export const categories = {
    attention: { id: 'attention', title: 'Needs your attention', tone: 'warning' },
    today: { id: 'today', title: 'Today and coming up', tone: 'info' },
    trends: { id: 'trends', title: 'Borrowing trends', tone: 'accent' },
    collection: { id: 'collection', title: 'Collection', tone: 'neutral' },
} as const satisfies Record<string, Category>;
