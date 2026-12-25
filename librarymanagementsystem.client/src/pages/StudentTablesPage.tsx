import { useMemo } from 'react';
import { isReadingRoomModel, sectionHooks } from '../api/resources.ts';
import {
    tableHooks,
    useCancelReservation,
    useRequestReservation,
    useReservations,
    useTableAvailability,
    useTableAvailabilityDays,
} from '../api/tables.ts';
import { ReservationRequestPage } from '../components/tables/ReservationRequestPage.tsx';

/** What is taken on a day, in the grid's shape. */
function useTableSlots(date: string) {
    const availability = useTableAvailability(date);
    return { data: availability.data?.map(slot => ({ ...slot, rowId: slot.tableId })), isError: availability.isError };
}

/** The same over several days, for the daily timeline. */
function useTableDaySlots(days: string[]) {
    const availability = useTableAvailabilityDays(days);
    const byDay = new Map(
        [...availability.byDay].map(([day, slots]) => [day, slots.map(slot => ({ ...slot, rowId: slot.tableId }))]),
    );
    return { byDay, isError: availability.isError };
}

/** Students file a request for a table; it only holds the table once a librarian approves it. */
export function StudentTablesPage() {
    const tables = tableHooks.useList();
    const sections = sectionHooks.useList();
    const reservations = useReservations();
    const request = useRequestReservation();
    const cancel = useCancelReservation();

    const tableList = tables.data;
    const rows = useMemo(
        () =>
            (tableList ?? [])
                .filter(table => table.isActive)
                .map(table => ({
                    id: table.id,
                    name: table.name,
                    title: `${table.name} · ${table.seats} seats${table.sectionName ? ` · ${table.sectionName}` : ''}`,
                })),
        [tableList],
    );

    const sectionList = sections.data;
    const rooms = useMemo(() => {
        const active = (tableList ?? []).filter(table => table.isActive);
        const readingRooms = (sectionList ?? []).filter(section => isReadingRoomModel(section.model));
        const groups = readingRooms.map(room => ({
            id: room.id,
            name: room.name,
            detail: room.floorName,
            tables: active.filter(table => table.sectionId === room.id),
        }));
        const elsewhere = active.filter(table => !readingRooms.some(room => room.id === table.sectionId));
        if (elsewhere.length > 0) groups.push({ id: 'elsewhere', name: 'Other tables', detail: 'Not in a reading room', tables: elsewhere });
        return groups;
    }, [tableList, sectionList]);

    return (
        <ReservationRequestPage
            rooms={rooms}
            useAvailabilityDays={useTableDaySlots}
            title="Reserve a table"
            description="Ask for a table in a reading room. A librarian has to approve your request before the table is yours."
            noun="table"
            targetLabel="Table"
            notePlaceholder="e.g. Group study for the chemistry exam"
            rows={rows}
            optionLabel={row => row.title ?? row.name}
            emptyText="There are no tables to reserve yet."
            footnote="A table is only yours once a librarian approves."
            wayTo={id => {
                const table = tableList?.find(t => t.id === id);
                // Only a table in a reading room has a place to walk to.
                const inRoom = sections.data?.some(room => room.id === table?.sectionId && isReadingRoomModel(room.model));
                return table && inRoom ? { kind: 'table', table } : null;
            }}
            useAvailability={useTableSlots}
            submit={({ targetId, ...body }, options) => request.mutate({ tableId: targetId, ...body }, options)}
            submitting={request.isPending}
            myHeading="My reservations"
            myEmptyText="You have no reservations yet."
            mine={(reservations.data ?? []).map(r => ({
                id: r.id,
                title: r.tableName,
                subtitle: r.sectionName,
                startUtc: r.startUtc,
                endUtc: r.endUtc,
                note: r.note,
                status: r.status,
                decidedByName: r.decidedByName,
                decisionNote: r.decisionNote,
            }))}
            mineLoading={reservations.isLoading}
            cancel={id => cancel.mutate(id)}
            cancelling={cancel.isPending}
            cancelError={cancel.isError ? cancel.error : null}
        />
    );
}
