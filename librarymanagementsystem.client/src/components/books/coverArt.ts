// Cloth-binding colours with a gilt or pale accent. A genre always gets the same one.
const palettes = [
    { background: '#6d1f2b', accent: '#e3b866' },
    { background: '#1f3a5f', accent: '#d9c184' },
    { background: '#234a37', accent: '#e0bd6f' },
    { background: '#4a2c58', accent: '#dcc58e' },
    { background: '#7a4416', accent: '#f0d594' },
    { background: '#1d4a50', accent: '#e6c47a' },
    { background: '#3b3b44', accent: '#cdb27a' },
    { background: '#5c2d1c', accent: '#e8c987' },
];

export function coverColors(genreName: string) {
    let hash = 0;
    for (const character of genreName) hash = (hash * 31 + character.charCodeAt(0)) >>> 0;
    return palettes[hash % palettes.length];
}

const lineLength = 12;
const maxLines = 4;

/** Breaks a title into the few short lines a cover has room for, ending with an ellipsis when it does not fit. */
export function wrapTitle(title: string): string[] {
    // A single word longer than a line is split, so nothing runs off the edge.
    const words = title.split(/\s+/).flatMap(word => word.match(new RegExp(`.{1,${lineLength}}`, 'g')) ?? []);
    const lines: string[] = [];

    for (const word of words) {
        const last = lines[lines.length - 1];
        if (last !== undefined && last.length + word.length + 1 <= lineLength) lines[lines.length - 1] = `${last} ${word}`;
        else lines.push(word);
    }

    if (lines.length <= maxLines) return lines;
    return [...lines.slice(0, maxLines - 1), `${lines[maxLines - 1].slice(0, lineLength - 1)}…`];
}
