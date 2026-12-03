/** The library's name, set the same way everywhere it appears. */
export function Brand({ className = '' }: { className?: string }) {
    return (
        <span className={`font-brand font-bold tracking-wide whitespace-nowrap text-primary ${className}`}>Alexandria</span>
    );
}
