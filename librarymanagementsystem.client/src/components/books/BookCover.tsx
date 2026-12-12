import type { Book } from '../../api/resources.ts';
import { coverColors, wrapTitle } from './coverArt.ts';

interface BookCoverProps {
    book: Pick<Book, 'title' | 'authors' | 'genreName' | 'coverUrl'>;
    /** Sets the size; the height follows from the width. */
    className?: string;
}

/** The uploaded cover when the book has one, otherwise one drawn from its title, author and genre. */
export function BookCover({ book, className = '' }: BookCoverProps) {
    const frame = `aspect-[2/3] shrink-0 rounded-sm shadow ${className}`;

    if (book.coverUrl) {
        return <img src={book.coverUrl} alt={`Cover of ${book.title}`} loading="lazy" className={`${frame} object-cover`} />;
    }

    const { background, accent } = coverColors(book.genreName);
    const lines = wrapTitle(book.title);
    const author = book.authors[0]?.name ?? '';

    return (
        // Drawn in a fixed 100x150 box, so the lettering scales with the cover from a table thumbnail to a card.
        <svg viewBox="0 0 100 150" role="img" aria-label={`Cover of ${book.title}`} className={frame}>
            <rect width="100" height="150" fill={background} />
            <rect width="7" height="150" fill="#000" opacity="0.25" />
            <rect x="12" y="8" width="81" height="134" fill="none" stroke={accent} strokeWidth="1" />
            <rect x="15" y="11" width="75" height="128" fill="none" stroke={accent} strokeWidth="0.4" />
            <g fill="#fdf6e3" fontFamily="Georgia, 'Times New Roman', serif" textAnchor="middle">
                {lines.map((line, index) => (
                    <text key={index} x="52.5" y={38 + index * 13} fontSize="10.5" fontWeight="bold">
                        {line}
                    </text>
                ))}
                <line x1="38" x2="67" y1="104" y2="104" stroke={accent} strokeWidth="1" />
                <text x="52.5" y="118" fontSize="7" textLength={author.length > 18 ? 68 : undefined} lengthAdjust="spacingAndGlyphs">
                    {author}
                </text>
                <text x="52.5" y="132" fontSize="5.5" fill={accent} letterSpacing="1">
                    {book.genreName.toUpperCase().slice(0, 18)}
                </text>
            </g>
        </svg>
    );
}
