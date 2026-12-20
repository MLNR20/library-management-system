import { useState } from 'react';

/** A reading room, and the tables in it when a table is what is being picked. */
export interface RoomGroup {
    id: string;
    name: string;
    detail: string;
    /** Absent when the room itself is picked. */
    tables?: { id: string; name: string; seats: number }[];
}

interface Props {
    rooms: RoomGroup[];
    /** The table or room whose times are shown. */
    selectedId: string;
    onSelect: (id: string) => void;
    emptyText: string;
}

/** A scrolling list of the reading rooms. Picking a room, or a table it opens to, shows its times. */
export function RoomTableList({ rooms, selectedId, onSelect, emptyText }: Props) {
    const selectedRoom = rooms.find(room => room.tables?.some(table => table.id === selectedId))?.id;
    // The room the student opened or closed themselves; until then, the one holding the chosen table is open.
    const [openId, setOpenId] = useState<string | null>();
    const open = openId === undefined ? selectedRoom : openId;

    return (
        <section aria-labelledby="rooms-heading" className="rounded-box border border-base-content/15">
            <h3 id="rooms-heading" className="border-b border-base-content/15 px-3 py-2 font-bold">
                Rooms
            </h3>
            {rooms.length === 0 ? (
                <p className="p-3 text-sm opacity-70">{emptyText}</p>
            ) : (
                <ul className="max-h-80 overflow-y-auto p-1">
                    {rooms.map(room => {
                        const tables = room.tables;
                        const chosen = !tables && room.id === selectedId;
                        return (
                            <li key={room.id}>
                                <button
                                    type="button"
                                    aria-expanded={tables ? open === room.id : undefined}
                                    aria-pressed={tables ? undefined : chosen}
                                    onClick={() => (tables ? setOpenId(open === room.id ? null : room.id) : onSelect(room.id))}
                                    className={`flex w-full cursor-pointer items-center justify-between gap-2 rounded px-2 py-2 text-left ${
                                        chosen ? 'bg-primary font-bold text-primary-content' : 'hover:bg-base-200'
                                    } ${selectedRoom === room.id ? 'font-bold' : ''}`}
                                >
                                    <span className="min-w-0">
                                        <span className="block truncate text-sm">{room.name}</span>
                                        <span className="block truncate text-xs font-normal opacity-60">{room.detail}</span>
                                    </span>
                                    {tables && (
                                        <span aria-hidden="true" className={`text-lg transition-transform ${open === room.id ? 'rotate-90' : ''}`}>
                                            ›
                                        </span>
                                    )}
                                </button>
                                {tables && open === room.id && (
                                    <ul className="mb-1 ml-3 border-l border-base-content/15 pl-1">
                                        {tables.length === 0 && <li className="px-2 py-1 text-xs opacity-60">No tables in this room.</li>}
                                        {tables.map(table => (
                                            <li key={table.id}>
                                                <button
                                                    type="button"
                                                    aria-pressed={table.id === selectedId}
                                                    onClick={() => onSelect(table.id)}
                                                    className={`flex w-full cursor-pointer items-center justify-between gap-2 rounded px-2 py-1 text-left text-sm ${
                                                        table.id === selectedId ? 'bg-primary font-bold text-primary-content' : 'hover:bg-base-200'
                                                    }`}
                                                >
                                                    <span className="truncate">{table.name}</span>
                                                    <span className="shrink-0 text-xs opacity-70">{table.seats} seats</span>
                                                </button>
                                            </li>
                                        ))}
                                    </ul>
                                )}
                            </li>
                        );
                    })}
                </ul>
            )}
        </section>
    );
}
