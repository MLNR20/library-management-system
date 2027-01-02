// Renders the real components to HTML through Vite, so no test packages are needed. Run with `npm test`.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { createElement } from 'react';
import { renderToStaticMarkup } from 'react-dom/server';
import { MemoryRouter } from 'react-router';
import { createServer } from 'vite';

let vite;
let load;

before(async () => {
    // Without the config file: that one sets up the dev server and its certificate.
    vite = await createServer({ configFile: false, appType: 'custom', logLevel: 'error', server: { middlewareMode: true, hmr: false } });
    load = path => vite.ssrLoadModule(path);
});

after(() => vite.close());

const refusal = type => ({ response: { status: 409, data: { type, detail: 'No.' } } });

test('a refused book deletion shows why, with only a Close button', async () => {
    const { ConfirmDialog } = await load('/src/components/ui/ConfirmDialog.tsx');
    const html = renderToStaticMarkup(
        createElement(ConfirmDialog, {
            open: true,
            title: 'Delete book',
            message: 'Delete "Dune"?',
            blocked: { title: 'This book cannot be deleted', reason: "'Dune' has loan or reservation history." },
            onConfirm() {},
            onCancel() {},
        }),
    );

    assert.match(html, /This book cannot be deleted/);
    assert.match(html, /role="alert"[^>]*>&#x27;Dune&#x27; has loan or reservation history\./);
    assert.match(html, />Close<\/button>/);
    assert.doesNotMatch(html, />Delete<\/button>|>Cancel<\/button>|Delete &quot;Dune&quot;/);
});

test('an ordinary deletion still asks for confirmation', async () => {
    const { ConfirmDialog } = await load('/src/components/ui/ConfirmDialog.tsx');
    const html = renderToStaticMarkup(
        createElement(ConfirmDialog, { open: true, title: 'Delete book', message: 'Sure?', onConfirm() {}, onCancel() {} }),
    );

    assert.match(html, />Cancel<\/button>/);
    assert.match(html, />Delete<\/button>/);
});

test('the unpaid-fee popup tells the reader to clear their fees', async () => {
    const { OutstandingFeesDialog } = await load('/src/components/penalties/OutstandingFeesDialog.tsx');
    const render = open =>
        renderToStaticMarkup(createElement(MemoryRouter, null, createElement(OutstandingFeesDialog, { open, onClose() {} })));

    assert.match(render(true), /You have unpaid penalty fees/);
    assert.match(render(true), /href="\/student\/loans"/);
    assert.doesNotMatch(render(false), /You have unpaid penalty fees/);
});

test('the client recognises the problem types the server sends', async () => {
    const { problemType, problemTypes } = await load('/src/lib/problems.ts');

    assert.equal(problemType(refusal('urn:lms:book-has-history')), problemTypes.bookHasHistory);
    assert.equal(problemType(refusal('urn:lms:outstanding-penalty-fees')), problemTypes.outstandingPenaltyFees);
    assert.equal(problemType(new Error('offline')), undefined);
    assert.equal(problemType(null), undefined);
});

test('a lost or damaged loan offers charging instead of approving a return', async () => {
    const { BookReservationStatus: Status, reservationActions } = await load('/src/api/bookReservations.ts');
    const { BookStatus } = await load('/src/api/resources.ts');
    const actions = (status, bookStatus) => reservationActions({ status, bookStatus, borrowingId: 'loan' });

    for (const status of [Status.Borrowed, Status.ReturnRequested]) {
        for (const bookStatus of [BookStatus.Lost, BookStatus.Damaged]) {
            assert.equal(actions(status, bookStatus).canCharge, true);
            assert.equal(actions(status, bookStatus).canApproveReturn, false);
        }
    }

    assert.equal(actions(Status.ReturnRequested, BookStatus.ReturnPending).canCharge, false);
    assert.equal(actions(Status.ForReimbursement, BookStatus.Lost).canCharge, false);
});

test("the reader's fee table lists the fee and offers no actions", async () => {
    const { DataTable } = await load('/src/components/data-table/DataTable.tsx');
    const { feeColumns } = await load('/src/components/penalties/penaltyColumns.tsx');
    const fee = {
        id: '1', bookTitle: 'Dune', penaltyAmount: 25, status: 0, dateIssuedUtc: '2026-12-26T00:00:00Z',
        clearedDateUtc: null, remarks: 'Water damage',
    };
    // The table asks the server for a page at a time; its first page is put in the cache so that nothing is requested.
    const client = new QueryClient();
    const source = { queryKey: ['penaltyFees'], url: '/penalty-fees/page' };
    client.setQueryData(['penaltyFees', 'page', source.url, { page: 1, pageSize: 10 }], { items: [fee], total: 1 });
    const html = renderToStaticMarkup(
        createElement(QueryClientProvider, { client }, createElement(DataTable, { source, columns: feeColumns })),
    );
    client.clear();

    for (const text of ['Dune', '25.00', 'Unpaid', 'Water damage', 'Cleared date']) assert.ok(html.includes(text), text);
    assert.doesNotMatch(html, />(Edit|Delete|Resolve|Clear)<|aria-label="(Edit|Delete|Resolve)/);
});

test('a deleted author stays tickable off a book that has it, and is not offered otherwise', async () => {
    const { FormBuilder } = await load('/src/components/form/FormBuilder.tsx');
    const { z } = await load('zod');
    const render = selected =>
        renderToStaticMarkup(
            createElement(FormBuilder, {
                schema: z.object({ authorIds: z.array(z.string()) }),
                fields: [
                    {
                        name: 'authorIds',
                        label: 'Authors',
                        type: 'checkboxGroup',
                        options: [{ value: 'a', label: 'Kept (deleted)', disabled: true }, { value: 'b', label: 'Listed' }],
                    },
                ],
                defaultValues: { authorIds: selected },
                onSubmit() {},
            }),
        );

    assert.match(render(['a']), /Kept \(deleted\)/);
    assert.doesNotMatch(render([]), /Kept \(deleted\)/);
    assert.match(render([]), /Listed/);
});
