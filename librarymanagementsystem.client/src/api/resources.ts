import { createCrudHooks } from '../lib/crud.ts';
import { compareNames } from '../lib/compareNames.ts';

// Mirrors the Dtos in LibraryManagementSystem.Server.

export interface Author {
    id: string;
    name: string;
    /** Deleted while books used it: not listed, and cannot be added to a book. */
    isArchived: boolean;
}
export interface AuthorRequest {
    name: string;
}

export interface Genre {
    id: string;
    name: string;
    description: string | null;
    /** A single Dewey Decimal number such as "510" or "516.3"; null when not set. */
    deweyNumber: string | null;
}
export interface GenreRequest {
    name: string;
    description: string | null;
    deweyNumber: string | null;
}

export interface Language {
    id: string;
    name: string;
    code: string | null;
    /** As for an author. */
    isArchived: boolean;
}
export interface LanguageRequest {
    name: string;
    code: string | null;
}

/** Numeric values match the server's BookStatus enum (serialised as numbers by default). */
export const BookStatus = {
    Available: 0,
    Borrowed: 1,
    Reserved: 2,
    Lost: 3,
    Damaged: 4,
    ReturnPending: 5,
} as const;
export type BookStatus = (typeof BookStatus)[keyof typeof BookStatus];

export const bookStatusLabels: Record<BookStatus, string> = {
    [BookStatus.Available]: 'Available',
    [BookStatus.Borrowed]: 'Borrowed',
    [BookStatus.Reserved]: 'Reserved',
    [BookStatus.Lost]: 'Lost',
    [BookStatus.Damaged]: 'Damaged',
    [BookStatus.ReturnPending]: 'Return pending',
};

export interface Floor {
    id: string;
    name: string;
    /** Cube-sized wings built beside the floor; they widen every floor. */
    wings: number;
}
export interface FloorRequest {
    name: string;
    wings: number;
}

/** How a shelf is turned on the 3D map, in degrees. The server only accepts these two. */
export type ShelfRotation = 90 | 180;
export const shelfRotations: readonly ShelfRotation[] = [90, 180];

export interface Shelf {
    id: string;
    name: string;
    floorId: string;
    floorName: string;
    rotation: ShelfRotation;
}
export interface ShelfRequest {
    name: string;
    floorId: string;
    rotation: ShelfRotation;
}

export interface Row {
    id: string;
    name: string;
    shelfId: string;
    shelfName: string;
    floorId: string;
    floorName: string;
}
export interface RowRequest {
    name: string;
    shelfId: string;
}

/** Numeric values match the server's SectionModel enum. */
export const SectionModel = {
    None: 0,
    Wing: 1,
    ReadingRoom: 2,
    /** A reading room built as a glass-walled room with a TV and a table. It is a reading room in every other way. */
    StudyRoom: 3,
} as const;
export type SectionModel = (typeof SectionModel)[keyof typeof SectionModel];

/** True for the models that are reading rooms: tables go in them and they can be reserved. */
export const isReadingRoomModel = (model: SectionModel) => model === SectionModel.ReadingRoom || model === SectionModel.StudyRoom;

export const sectionModelLabels: Record<SectionModel, string> = {
    [SectionModel.None]: 'None',
    [SectionModel.Wing]: 'Wing',
    [SectionModel.ReadingRoom]: 'Reading room',
    [SectionModel.StudyRoom]: 'Study room (glass walls, TV, table)',
};

export interface Section {
    id: string;
    name: string;
    floorId: string;
    floorName: string;
    shelfId: string;
    shelfName: string;
    /** Anything but None extends the section's floor with a wing or reading room. */
    model: SectionModel;
}
export interface SectionRequest {
    name: string;
    floorId: string;
    shelfId: string;
    model: SectionModel;
}

/** "Floor 1 › Shelf A › Row 3" */
export const rowLabel = (row: Row) => `${row.floorName} › ${row.shelfName} › ${row.name}`;

export interface Book {
    id: string;
    title: string;
    isbn: string;
    edition: string | null;
    pages: number;
    status: BookStatus;
    dateAcquired: string; // yyyy-MM-dd
    genreId: string;
    genreName: string;
    authors: Author[];
    languages: Language[];
    rows: Row[];
    /** Changes with every save of the book. */
    version: number;
    /** Where the uploaded cover is served from; null when the book has none and one is drawn instead. */
    coverUrl: string | null;
}
/** The stored name of a book's uploaded cover, to send back when saving it; null when there is none. */
export const coverFileName = (book: Book) => book.coverUrl?.split('/').pop() ?? null;

export interface BookRequest {
    /** The name the cover upload returned. Leaving it null removes any uploaded cover. */
    coverFileName: string | null;
    /** For an update: the version of the book as it was read, so that a stale edit is refused. */
    version?: number;
    title: string;
    isbn: string;
    edition: string | null;
    pages: number;
    status: BookStatus;
    dateAcquired: string;
    genreId: string;
    authorIds: string[];
    languageIds: string[];
    rowIds: string[];
}

export interface Announcement {
    id: string;
    title: string;
    /** HTML from the rich text editor, already cleaned by the server. */
    body: string;
    /** Null when the announcement is for the entire library. */
    floorId: string | null;
    floorName: string | null;
    createdAt: string;
}
export interface AnnouncementRequest {
    title: string;
    body: string;
    floorId: string | null;
}

export interface NewsPost {
    id: string;
    title: string;
    /** HTML from the rich text editor, already cleaned by the server. */
    body: string;
    /** Where the cover image is served from; null when the article has none. */
    imageUrl: string | null;
    createdAt: string;
}
export interface NewsPostRequest {
    title: string;
    body: string;
    /** The name the image upload returned; null for no cover image. */
    imageFileName: string | null;
}

export interface Faq {
    id: string;
    question: string;
    /** HTML from the rich text editor, already cleaned by the server. */
    answer: string;
    /** Lowest first. */
    position: number;
    createdAt: string;
}
export interface FaqRequest {
    question: string;
    answer: string;
    position: number;
}

export const bookHooks =createCrudHooks<Book, BookRequest>('books');
export const authorHooks = createCrudHooks<Author, AuthorRequest>('authors');
export const genreHooks = createCrudHooks<Genre, GenreRequest>('genres');
export const languageHooks = createCrudHooks<Language, LanguageRequest>('languages');
export const floorHooks = createCrudHooks<Floor, FloorRequest>('floors');
export const shelfHooks = createCrudHooks<Shelf, ShelfRequest>('shelves');
export const rowHooks = createCrudHooks<Row, RowRequest>('rows');
export const sectionHooks = createCrudHooks<Section, SectionRequest>('sections', (a, b) => compareNames(a.name, b.name));
export const announcementHooks = createCrudHooks<Announcement, AnnouncementRequest>('announcements');
export const newsHooks = createCrudHooks<NewsPost, NewsPostRequest>('news');
export const faqHooks = createCrudHooks<Faq, FaqRequest>('faqs');
