import { SectionModel } from '../../api/resources.ts';
import { LOBBY_WIDTH, MIN_HALL, QUARTERS, STUDY_ROOM_DEPTH, STUDY_ROOM_WIDTH, quarterRect } from '../../lib/libraryLayout.ts';
import type { FloorLayout, WingLayout } from '../../lib/libraryLayout.ts';

// Where things stand on a floor. Shared by the 3D models and by the route finder, so a route never cuts through furniture.
//
// The hall is a square, `hall` across, plus a little extra length on the side of the main door: x runs from the west wall
// (the main door, at westEdge) to the east wall (at hall / 2), z from the north (back) wall to the south (front) wall. A cross of carpet runs through the middle, ending at a door on the west, north and south
// walls and at the foot of the stairs on the east arm. The carpet cross divides the hall into its wings (four quarters, or two halves).

export const SLAB_THICKNESS = 0.2;
/** How much further than the square the floor and walls run on the side of the main door, which the stairs face. */
export const WEST_EXTENSION = 2;
/** X of the west wall, the one with the main door. */
export const westEdge = (hall: number) => -hall / 2 - WEST_EXTENSION;
/** Gap between the top of the stairs and the east wall: the flight stands a little way towards the door. */
export const STAIR_SETBACK = 0.8;
/** Flat part of the stairwell at the top of a flight: the next floor's slab is only laid here. */
export const STAIR_LANDING = 1.2;
/** Gap between the end of the flight and the first step. */
export const STAIR_EDGE = 0.2;
const MAX_RISE = 0.35;
/** Headroom the opening in the floor above must give over the steps. */
const STAIR_HEADROOM = 2.4;

/** The stairs are one wide flight along the east arm of the carpet cross, every floor the same, climbing east towards the east wall. */
export const STAIR_WIDTH = 1.8;
/** Depth of one step; the flight is as long as it takes to climb a storey at that slope, so taller floors get longer stairs. */
const STEP_RUN = 0.27;
export const stairLength = (storey: number) => Math.ceil(storey / MAX_RISE) * STEP_RUN + STAIR_EDGE + STAIR_LANDING;

export function stairGeometry(storey: number) {
    const count = Math.ceil(storey / MAX_RISE);
    return { count, rise: storey / count, run: STEP_RUN };
}

/** Length (along x, back from the end of the flight) of the opening in the floor above: just the part of the flight within head height of it. */
export function stairHole(storey: number) {
    const { rise, run } = stairGeometry(storey);
    return STAIR_LANDING + Math.ceil(STAIR_HEADROOM / rise) * run + 0.3;
}

/** Where the flight stands: it ends just short of the east wall; its foot (the first step) faces the main door in the west wall. */
export function flightFrame(hall: number, storey: number) {
    const length = stairLength(storey);
    const end = hall / 2 - STAIR_SETBACK;
    return { length, centre: end - length / 2, start: end - length, end };
}

/** Width of the opening of the tall round-headed windows on the walls. */
export const WINDOW_WIDTH = 2.6;
/** The windows start well above the panelling and the low bookcases, leaving a band of plain wall under each. */
export const WINDOW_SILL = 2.2;
/** Width of the band of dressed stone round a window. */
export const WINDOW_SURROUND = 0.22;
/** Height of the entablature along the top of the walls: architrave, frieze and cornice. */
export const ENTABLATURE_HEIGHT = 1.04;
/** Distance from the middle of a wall to its first window, and from one window to the next. */
const ARCH_FIRST = 3.9;
const ARCH_SPACING = 4;

/**
 * Height of the straight sides of a window, under its round head, on a wall `wallHeight` tall: the windows rise most of
 * the way up the wall and stop a little short of the entablature.
 */
export function windowStraight(wallHeight: number): number {
    const head = WINDOW_WIDTH / 2 + WINDOW_SURROUND;
    return Math.min(4.6, Math.max(1.6, wallHeight - ENTABLATURE_HEIGHT - 0.75 - head - WINDOW_SILL));
}

/** One of the tall windows on a wall: the middle of its sill line on the wall's inside face, and the turn that faces it into the hall. */
export interface WallWindow {
    x: number;
    z: number;
    rotationY: number;
}

/**
 * Where the windows stand: the same row on the back, east and west walls, spaced evenly either side of the middle of the
 * wall (where the north door, the stairs and the main door are) and stopping short of the corners. The front wall is glass.
 */
export function wallWindows(hall: number): WallWindow[] {
    const offsets: number[] = [];
    const reach = hall / 2 - WINDOW_WIDTH / 2 - WINDOW_SURROUND - 0.9;
    for (let along = ARCH_FIRST; along <= reach; along += ARCH_SPACING) offsets.push(-along, along);
    offsets.sort((a, b) => a - b);
    return [
        ...offsets.map(x => ({ x, z: -hall / 2, rotationY: 0 })),
        ...offsets.map(z => ({ x: hall / 2, z, rotationY: -Math.PI / 2 })),
        ...offsets.map(z => ({ x: westEdge(hall), z, rotationY: Math.PI / 2 })),
    ];
}

/** Half the width of a door with its frame; the panelling stops this far either side of a door's middle. */
export const DOOR_HALF = 1.5;

/** The doors at the ends of the carpet cross: west (the main door), north and south. */
export const doorPositions = (hall: number) => ({
    west: { x: westEdge(hall), z: 0 },
    north: { x: 0, z: -hall / 2 },
    south: { x: 0, z: hall / 2 },
});

/** Radius of a column's shaft at its foot. */
export const COLUMN_RADIUS = 0.2;
/** Half the width of the square plinth a column stands on: what it takes up on the floor. */
export const COLUMN_BASE_HALF = 0.25;
/** Width of the carpet that runs down each arm of the cross. */
export const WALKWAY_WIDTH = 1.4;
/**
 * Distance from the middle of a carpet arm to its columns: the two lines of an arm stand 3 apart, well off the carpet's
 * edges but still inside the aisle the shelves keep clear (half of CROSS_GAP).
 */
const COLUMN_OFFSET = 1.5;
/** Distance between the two columns of a colonnade. */
export const COLUMN_SPACING = 5;
/**
 * Nearest a column stands to the crossing, where the two carpets meet; the same either side of it. Further out than
 * COLUMN_OFFSET, so the first columns of two neighbouring arms do not crowd each other at the corners of the crossing.
 */
const COLUMN_FIRST = 2.6;
/** Every colonnade has this many columns. */
const COLUMNS_PER_LINE = 2;

/** X positions of the columns that used to stand along the front edge; the reading tables still keep to their spacing. */
function frontColumnXs(hall: number): number[] {
    const xs: number[] = [];
    for (let x = 1.5; x <= hall / 2 - 0.5; x += 4) xs.push(-x, x);
    return xs.sort((a, b) => a - b);
}

/** A line of freestanding columns beside one arm of the carpet cross. */
export interface Colonnade {
    columns: { x: number; z: number }[];
    /** Middle of the line. */
    x: number;
    z: number;
    /** True when the line runs along x (beside the west or east arm), false when it runs along z. */
    alongX: boolean;
    /** Distance between the first and the last column. */
    span: number;
}

/**
 * The lines of columns on the ground floor: one either side of each arm of the carpet cross, each of two columns starting
 * near the crossing and running out along the arm. An arm with no room for both columns (the east arm, which ends at the
 * foot of the stairs) gets none.
 */
export function colonnades(hall: number, storey: number): Colonnade[] {
    const alongs = Array.from({ length: COLUMNS_PER_LINE }, (_, i) => COLUMN_FIRST + i * COLUMN_SPACING);
    const reach = alongs[alongs.length - 1];
    if (reach > hall / 2 - 2.5) return [];
    const middle = (alongs[0] + reach) / 2;
    const span = reach - alongs[0];
    const eastRoom = flightFrame(hall, storey).start - 0.6;
    const lines: Colonnade[] = [];

    for (const side of [-1, 1]) {
        const offset = side * COLUMN_OFFSET;
        // West and east arms: the west one runs out to the main door, the east one only if both columns fit before the stairs.
        for (const way of [-1, 1]) {
            if (way > 0 && reach > eastRoom) continue;
            lines.push({ columns: alongs.map(a => ({ x: way * a, z: offset })), x: way * middle, z: offset, alongX: true, span });
        }
        // North and south arms: both run out towards a door.
        for (const way of [-1, 1]) {
            lines.push({ columns: alongs.map(a => ({ x: offset, z: way * a })), x: offset, z: way * middle, alongX: false, span });
        }
    }
    return lines;
}

/** Where every column of the ground floor stands. */
export const columnPositions = (hall: number, storey: number) => colonnades(hall, storey).flatMap(line => line.columns);

export const TABLE_LENGTH = 1.5;
export const TABLE_DEPTH = 0.8;
export const TABLE_HEIGHT = 0.75;
/** How far a chair stands from the middle of its table, along z. */
export const CHAIR_OFFSET = 0.8;

/** X positions of the reading tables along the front strip, each side of the south door. */
export function tableXs(hall: number): number[] {
    const side = frontColumnXs(hall).filter(x => x > 0);
    const xs = side.slice(1).map((x, i) => (x + side[i]) / 2);
    return [...xs.map(x => -x).reverse(), ...xs];
}

export const tableZ = (hall: number) => hall / 2 - 1.1;

/**
 * Where the tables of a reading-room wing stand: two in each of its quarters, at the outer end of the quarter (towards the
 * north or south wall), clear of the shelves that are counted out from the cross. `z` is shared by the pair.
 */
export function readingTables(hall: number, wing: WingLayout): { z: number; xs: number[] }[] {
    return wing.quarters.map(quarter => {
        const rect = quarterRect(hall, quarter);
        const outward = QUARTERS[quarter].sz;
        return { z: rect.z + outward * (rect.hz - 1.4), xs: [rect.x - rect.hx / 2, rect.x + rect.hx / 2] };
    });
}

// The study room: a glass-walled room at the outer end of a quarter, beyond the last row of shelves. Its door is in the wall
// that faces the carpet cross. In the room's own space the door is on the +z side and the TV on the wall at the -z side.
export const STUDY_WALL = 0.1;
export const STUDY_HEIGHT = 2.9;
export const STUDY_DOOR_WIDTH = 1.3;
export const STUDY_DOOR_HEIGHT = 2.1;
/** Where the table stands along z in the room's own space, and the TV's height on the wall. */
export const STUDY_TABLE_Z = -0.2;
export const STUDY_TV_HEIGHT = 1.55;

export interface StudyRoomPlace {
    /** Middle of the room on the floor. */
    x: number;
    z: number;
    /** Which way the door faces along z: +1 towards the south wall, -1 towards the north wall. */
    door: 1 | -1;
}

/** One study room for each quarter of the wing, flush with the outer edge of the quarter, the door facing the cross. */
export function studyRooms(hall: number, wing: WingLayout): StudyRoomPlace[] {
    return wing.quarters.map(quarter => {
        const rect = quarterRect(hall, quarter);
        const outward = QUARTERS[quarter].sz;
        const edge = rect.z + outward * rect.hz;
        return { x: rect.x, z: edge - outward * (STUDY_ROOM_DEPTH / 2 + 0.15), door: (outward < 0 ? 1 : -1) as 1 | -1 };
    });
}

/** A point given in the room's own space (x across, z towards the door), on the floor. */
export const studyPoint = (room: StudyRoomPlace, x: number, z: number): [number, number] => [room.x + room.door * x, room.z + room.door * z];

/** The room's walls as boxes on the floor: three solid walls, and the glass front on either side of the door. */
function studyRoomRects(room: StudyRoomPlace): FloorRect[] {
    const W = STUDY_ROOM_WIDTH;
    const D = STUDY_ROOM_DEPTH;
    const t = STUDY_WALL;
    const piece = (W - STUDY_DOOR_WIDTH) / 2;
    const rect = (x: number, z: number, hx: number, hz: number): FloorRect => {
        const [wx, wz] = studyPoint(room, x, z);
        return { x: wx, z: wz, hx, hz };
    };
    return [
        rect(0, -(D / 2 - t / 2), W / 2, t / 2),
        rect(-(W / 2 - t / 2), 0, t / 2, D / 2),
        rect(W / 2 - t / 2, 0, t / 2, D / 2),
        rect(-(STUDY_DOOR_WIDTH / 2 + piece / 2), D / 2 - t / 2, piece / 2, t / 2),
        rect(STUDY_DOOR_WIDTH / 2 + piece / 2, D / 2 - t / 2, piece / 2, t / 2),
    ];
}

export const DESK_LENGTH = 2;
export const DESK_DEPTH = 0.75;
export const DESK_HEIGHT = 1.05;

/** The librarian's desk: against the back wall, past the lobby by the main door, away from the north door's aisle. */
export const deskPosition = (hall: number) => ({
    x: westEdge(hall) + LOBBY_WIDTH + 0.5 + DESK_LENGTH / 2,
    z: -hall / 2 + 1.15,
});

/** How far the low bookcases along the walls reach into the hall, the width of one of their bays, and their height. */
export const WALL_CASE_DEPTH = 0.45;
export const WALL_CASE_BAY = 0.9;
export const WALL_CASE_HEIGHT = 1.68;
/** Clearance kept round a door with its planters, and in from each corner (where a planter stands). */
const CASE_DOOR_CLEARANCE = DOOR_HALF + 1.8;
const CASE_CORNER_CLEARANCE = 1.5;

/** A run of low bookcases against a wall: the middle of its back on the wall, the turn that faces it into the hall, and its bays. */
export interface WallCaseRun {
    x: number;
    z: number;
    rotationY: number;
    bays: number;
    /** True for runs on the east and west walls, which run along z. */
    alongZ: boolean;
}

/** What is left of the stretch [from, to] once the `gaps` are taken out of it. */
function stretches(from: number, to: number, gaps: [number, number][]): [number, number][] {
    let pieces: [number, number][] = [[from, to]];
    for (const [a, b] of gaps) {
        pieces = pieces.flatMap(([p, q]): [number, number][] =>
            b <= p || a >= q ? [[p, q]] : ([[p, Math.min(q, a)], [Math.max(p, b), q]] as [number, number][]).filter(([s, e]) => e > s),
        );
    }
    return pieces;
}

/**
 * Where the ground floor's low bookcases stand: along the back, east and west walls (the front wall is glass), in runs of
 * whole bays, keeping clear of the doors and the planters beside them, the corners, the librarian's desk and the foot of
 * the stairs against the east wall. They stay below the window sills.
 */
export function wallBookcaseRuns(hall: number): WallCaseRun[] {
    const reach = hall / 2 - CASE_CORNER_CLEARANCE;
    const desk = deskPosition(hall);
    const door: [number, number] = [-CASE_DOOR_CLEARANCE, CASE_DOOR_CLEARANCE];
    const walls = [
        // The back wall runs on into the extension by the main door.
        { from: -reach - WEST_EXTENSION, gaps: [door, [desk.x - DESK_LENGTH / 2 - 0.5, desk.x + DESK_LENGTH / 2 + 0.5]] as [number, number][], place: (c: number) => ({ x: c, z: -hall / 2, rotationY: 0, alongZ: false }) },
        { from: -reach, gaps: [[-STAIR_WIDTH / 2 - 0.7, STAIR_WIDTH / 2 + 0.7]] as [number, number][], place: (c: number) => ({ x: hall / 2, z: c, rotationY: -Math.PI / 2, alongZ: true }) },
        { from: -reach, gaps: [door], place: (c: number) => ({ x: westEdge(hall), z: c, rotationY: Math.PI / 2, alongZ: true }) },
    ];
    return walls.flatMap(wall =>
        stretches(wall.from, reach, wall.gaps)
            .map(([a, b]) => ({ centre: (a + b) / 2, bays: Math.floor((b - a) / WALL_CASE_BAY) }))
            .filter(run => run.bays > 0)
            .map(run => ({ ...wall.place(run.centre), bays: run.bays })),
    );
}

/** Just inside the main door in the west wall. */
export const entrancePoint = (hall: number) => ({ x: westEdge(hall) + 0.9, z: 0 });

/** An axis-aligned box on the floor, given by its centre and half sizes. */
export interface FloorRect {
    x: number;
    z: number;
    hx: number;
    hz: number;
}

/**
 * Everything on a floor that is not a shelf: tables with their chairs, the stairs, and on the ground floor the librarian's
 * desk and the colonnades beside the carpet.
 */
export function furnitureRects(hall: number, ground: boolean, wings: WingLayout[] = [], storey = 7): FloorRect[] {
    const rects: FloorRect[] = [];

    for (const wing of wings) {
        if (wing.model !== SectionModel.ReadingRoom) continue;
        for (const { z, xs } of readingTables(hall, wing)) {
            for (const x of xs) rects.push({ x, z, hx: TABLE_LENGTH / 2, hz: CHAIR_OFFSET + 0.25 });
        }
    }

    for (const wing of wings) {
        if (wing.model !== SectionModel.StudyRoom) continue;
        for (const room of studyRooms(hall, wing)) rects.push(...studyRoomRects(room));
    }

    for (const x of tableXs(hall)) {
        rects.push({ x, z: tableZ(hall), hx: TABLE_LENGTH / 2, hz: CHAIR_OFFSET + 0.25 });
    }
    if (ground) {
        for (const { x, z } of columnPositions(hall, storey)) {
            rects.push({ x, z, hx: COLUMN_BASE_HALF, hz: COLUMN_BASE_HALF });
        }
        for (const run of wallBookcaseRuns(hall)) {
            const half = (run.bays * WALL_CASE_BAY) / 2;
            const inward = { x: Math.sin(run.rotationY), z: Math.cos(run.rotationY) };
            const middle = { x: run.x + (inward.x * WALL_CASE_DEPTH) / 2, z: run.z + (inward.z * WALL_CASE_DEPTH) / 2 };
            rects.push(
                run.alongZ
                    ? { ...middle, hx: WALL_CASE_DEPTH / 2, hz: half }
                    : { ...middle, hx: half, hz: WALL_CASE_DEPTH / 2 },
            );
        }
        const desk = deskPosition(hall);
        // The librarian's chair stands behind the desk.
        rects.push({ x: desk.x, z: desk.z - 0.3, hx: DESK_LENGTH / 2, hz: DESK_DEPTH / 2 + 0.3 });
    }
    const { length, centre } = flightFrame(hall, storey);
    rects.push({ x: centre, z: 0, hx: length / 2, hz: STAIR_WIDTH / 2 });

    return rects;
}

/** Size of the space the visible floors share: one square footprint for all (the hall, wings included), and the height of one storey. */
export function sceneMetrics(floors: FloorLayout[]) {
    // Tall enough for the tallest shelf plus plenty of headroom for the shelves to climb; it is also the rise of the stairs.
    const storey = Math.max(6, ...floors.map(f => f.height)) + 4;
    // Big enough for every floor's shelves, and for the lobby by the door plus the whole flight of stairs.
    const side = Math.max(MIN_HALL, LOBBY_WIDTH + 1 + stairLength(storey), ...floors.map(f => f.width));
    return { width: side, depth: side, storey };
}
