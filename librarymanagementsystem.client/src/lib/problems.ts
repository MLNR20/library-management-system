// The "type" of the API's problem responses that the client treats specially. Mirrors the ProblemType constants on the server.

export const problemTypes = {
    outstandingPenaltyFees: 'urn:lms:outstanding-penalty-fees',
    bookHasHistory: 'urn:lms:book-has-history',
} as const;

/** The problem type of a failed request, or undefined when there is none. */
export function problemType(error: unknown): string | undefined {
    const data = (error as { response?: { data?: unknown } } | null | undefined)?.response?.data;
    const type = (data as { type?: unknown } | undefined)?.type;
    return typeof type === 'string' ? type : undefined;
}
