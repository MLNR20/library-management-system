import { lazy, Suspense } from 'react';
import { Modal } from '../ui/Modal.tsx';
import { bookHooks } from '../../api/resources.ts';
import type { FindTarget } from './StudentLibraryView.tsx';

// The 3D scene is heavy, so it loads only when someone asks for the way to something.
const StudentLibraryView = lazy(() =>
    import('./StudentLibraryView.tsx').then(module => ({
        default: module.StudentLibraryView,
    })),
);

const idOf = (target: FindTarget) =>
    target.kind === 'book' ? target.book.id : target.kind === 'table' ? target.table.id : target.room.id;

interface WayDialogProps {
    /** Where the way leads, or null to keep the dialog shut. Keep the same object while it is open. */
    target: FindTarget | null;
    /** Start walking there straight away. */
    walk: boolean;
    onClose: () => void;
}

/** The way to a book, table or reading room, shown in the 3D library in a dialog. */
export function WayDialog({ target, walk, onClose }: WayDialogProps) {
    return (
        // No scale or translate on the box: either would keep the walk's full-screen view inside it.
        <Modal open={target !== null} title="Find your way" onClose={onClose} className="max-w-3xl scale-none! translate-none!">
            {target && <Way target={target} walk={walk} onClose={onClose} />}
        </Modal>
    );
}

/** Mounted only while the dialog is open, so the books (which fill the shelves in 3D) are not fetched before then. */
function Way({ target, walk, onClose }: WayDialogProps & { target: FindTarget }) {
    const books = bookHooks.useList();

    return (
        <Suspense
            fallback={
                <div className="flex h-80 items-center justify-center">
                    <span className="loading loading-spinner loading-lg" />
                </div>
            }
        >
            <StudentLibraryView
                books={books.data ?? []}
                target={target}
                onClearSelection={onClose}
                walkRequest={walk ? { targetId: idOf(target), id: 1 } : null}
            />
        </Suspense>
    );
}
