import { PenaltyFeeStatus } from '../../api/penalties.ts';
import type { PenaltyFee } from '../../api/penalties.ts';
import { formatDay } from '../../api/bookReservations.ts';
import { createDataTableColumnHelper } from '../data-table/tableConfig.ts';

const amount = new Intl.NumberFormat(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const helper = createDataTableColumnHelper<PenaltyFee>();

// Shared by the reader's and the staff's tables; kept at module scope so the columns are stable.
export const feeColumns = helper.columns([
    helper.accessor('bookTitle', { header: 'Book' }),
    helper.accessor('penaltyAmount', { header: 'Amount', cell: info => amount.format(info.getValue()) }),
    helper.accessor(fee => (fee.status === PenaltyFeeStatus.Cleared ? 'Cleared' : 'Unpaid'), {
        id: 'status',
        header: 'Status',
        filterFn: 'equalsString',
        cell: info => (
            <span className={`badge ${info.getValue() === 'Cleared' ? 'badge-success' : 'badge-error'}`}>{info.getValue()}</span>
        ),
    }),
    helper.accessor('dateIssuedUtc', { header: 'Date issued', cell: info => formatDay(info.getValue()) }),
    helper.accessor(fee => fee.clearedDateUtc ?? '', {
        id: 'clearedDateUtc',
        header: 'Cleared date',
        cell: info => (info.getValue() ? formatDay(info.getValue()) : '—'),
    }),
    helper.accessor(fee => fee.remarks ?? '', { id: 'remarks', header: 'Remarks', cell: info => info.getValue() || '—' }),
]);

export const feeStatusFilter = {
    columnId: 'status',
    label: 'Statuses',
    options: [
        { value: 'Unpaid', label: 'Unpaid' },
        { value: 'Cleared', label: 'Cleared' },
    ],
};
