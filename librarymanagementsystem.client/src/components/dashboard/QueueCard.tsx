import type { ReactNode } from 'react';
import { getErrorMessage } from '../../lib/api.ts';
import { CheckCircleIcon } from '../ui/icons.tsx';

interface QueueCardProps {
    title: string;
    description: string;
    /** Shown beside the title once the data has arrived. */
    count?: number;
    badgeClass?: string;
    /** A link or control on the right of the title. */
    actions?: ReactNode;
    /** What the card reads from: it covers loading and failure. */
    query: { isError: boolean; isLoading: boolean; error: unknown };
    empty: boolean;
    emptyMessage: string;
    /** Why the last button press in the card failed. */
    actionError?: string;
    children: ReactNode;
}

/** A dashboard card that lists things, with the loading, failed and nothing-to-show states in one place. */
export function QueueCard({ title, description, count, badgeClass = 'badge-info', actions, query, empty, emptyMessage, actionError, children }: QueueCardProps) {
    return (
        <div className="card card-border border-base-content/15 bg-base-100">
            <div className="card-body">
                <div className="flex flex-wrap items-center justify-between gap-2">
                    <h3 className="card-title text-base">
                        {title}
                        {count !== undefined && <span className={`badge ${badgeClass}`}>{count}</span>}
                    </h3>
                    {actions}
                </div>
                <p className="text-sm opacity-70">{description}</p>

                {actionError && (
                    <div role="alert" className="alert alert-error alert-soft">
                        {actionError}
                    </div>
                )}

                {query.isError ? (
                    <div role="alert" className="alert alert-error alert-soft">
                        Could not load this list: {getErrorMessage(query.error)}
                    </div>
                ) : query.isLoading ? (
                    <span className="loading loading-spinner" />
                ) : empty ? (
                    <p className="flex items-center gap-2 rounded-field bg-base-200 px-3 py-2 text-sm opacity-70">
                        <CheckCircleIcon className="h-4 w-4 shrink-0" />
                        {emptyMessage}
                    </p>
                ) : (
                    <div className="overflow-x-auto">{children}</div>
                )}
            </div>
        </div>
    );
}
