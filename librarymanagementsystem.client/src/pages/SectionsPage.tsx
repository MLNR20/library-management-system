import { useMemo } from 'react';
import { z } from 'zod';
import { CrudPage } from '../components/crud/CrudPage.tsx';
import { createDataTableColumnHelper } from '../components/data-table/tableConfig.ts';
import type { DataTableFilter } from '../components/data-table/tableConfig.ts';
import type { FormField } from '../components/form/FormBuilder.tsx';
import { RoomCell } from '../components/tables/RoomCell.tsx';
import { floorHooks, sectionHooks, sectionModelLabels, shelfHooks } from '../api/resources.ts';
import type { Section, SectionModel } from '../api/resources.ts';

const helper = createDataTableColumnHelper<Section>();
const columns = helper.columns([
    helper.accessor('name', { header: 'Name' }),
    helper.accessor('floorName', { header: 'Floor' }),
    helper.accessor('shelfName', { header: 'Shelf' }),
    helper.accessor(section => sectionModelLabels[section.model], { id: 'model', header: 'Model' }),
    // A reading room also shows what it holds and how it is booked.
    helper.display({ id: 'room', header: 'Room', cell: info => <RoomCell section={info.row.original} part="furnishing" /> }),
    helper.display({ id: 'roomBookings', header: 'Room reservations', cell: info => <RoomCell section={info.row.original} part="bookings" /> }),
]);

const modelOptions = Object.entries(sectionModelLabels).map(([value, label]) => ({ value, label }));

const sectionSchema = z.object({
    name: z.string().trim().min(1, 'Name is required').max(100, 'Name must be at most 100 characters'),
    floorId: z.string().min(1, 'Select a floor'),
    shelfId: z.string().min(1, 'Select a shelf'),
    model: z.enum(['0', '1', '2', '3']),
});
type SectionFormInput = z.input<typeof sectionSchema>;

export function SectionsPage() {
    const floors = floorHooks.useList().data;
    const shelves = shelfHooks.useList().data;

    const fields = useMemo<FormField<SectionFormInput>[]>(
        () => [
            { name: 'name', label: 'Name', type: 'text', placeholder: 'e.g. Reference', span: 2 },
            {
                name: 'floorId',
                label: 'Floor',
                type: 'select',
                placeholder: 'Select a floor',
                options: (floors ?? []).map(f => ({ value: f.id, label: f.name })),
            },
            {
                name: 'shelfId',
                label: 'Shelf',
                type: 'select',
                placeholder: 'Select a shelf',
                description: 'The shelf must be on the selected floor.',
                options: (shelves ?? []).map(s => ({ value: s.id, label: `${s.floorName} › ${s.name}` })),
            },
            {
                name: 'model',
                label: 'Model',
                type: 'select',
                description: "On the 3D map a reading room puts tables and chairs in the wing this section's shelf stands in; a wing just names that wing after the section.",
                options: modelOptions,
                span: 2,
            },
        ],
        [floors, shelves],
    );

    const filters = useMemo<DataTableFilter[]>(
        () => [
            { id: 'floorId', label: 'Floors', options: (floors ?? []).map(f => ({ value: f.id, label: f.name })) },
            { id: 'model', label: 'Models', options: modelOptions },
        ],
        [floors],
    );

    return (
        <CrudPage
            filters={filters}
            title="Sections"
            singular="section"
            description="Named areas of the library, each assigned to a floor and a shelf. A section with a wing or reading room model names, or furnishes, the wing its shelf stands in."
            hooks={sectionHooks}
            columns={columns}
            schema={sectionSchema}
            fields={fields}
            newDefaults={{ name: '', floorId: '', shelfId: '', model: '0' }}
            toFormValues={section => ({
                name: section.name,
                floorId: section.floorId,
                shelfId: section.shelfId,
                model: String(section.model) as SectionFormInput['model'],
            })}
            toRequest={values => ({
                name: values.name,
                floorId: values.floorId,
                shelfId: values.shelfId,
                model: Number(values.model) as SectionModel,
            })}
            itemLabel={section => section.name}
        />
    );
}
