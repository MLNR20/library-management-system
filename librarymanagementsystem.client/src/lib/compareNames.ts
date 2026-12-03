// A trailing Roman numeral up to XXXIX, as in "Reading Room IX".
const ROMAN_SUFFIX = / (?=[IVX])(X{0,3})(IX|IV|V?I{0,3})$/;
const ROMAN_DIGITS: Record<string, number> = { I: 1, IV: 4, V: 5, IX: 9 };

const collator = new Intl.Collator(undefined, { numeric: true, sensitivity: 'base' });

/** The name with its Roman numeral written as a number, so that it sorts by value. */
function sortKey(name: string) {
    return name.replace(ROMAN_SUFFIX, (_, tens: string, units: string) => {
        const unit = ROMAN_DIGITS[units] ?? (units.startsWith('V') ? 4 + units.length : units.length);
        return ` ${tens.length * 10 + unit}`;
    });
}

/** Orders names the way people count them: "Room V" before "Room IX", and "Row 2" before "Row 10". */
export function compareNames(a: string, b: string) {
    return collator.compare(sortKey(a), sortKey(b));
}
