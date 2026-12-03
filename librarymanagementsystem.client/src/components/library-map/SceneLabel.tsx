import { useMemo } from 'react';
import type { ComponentProps } from 'react';
import { useThree } from '@react-three/fiber';
import { Html } from '@react-three/drei';

/**
 * drei's Html, mounted on the canvas's own parent from the start. Left to itself it moves to the event target once that
 * is connected, making a second React root on the same element, and leaving the page then throws a removeChild error.
 */
export function SceneLabel(props: Omit<ComponentProps<typeof Html>, 'portal'>) {
    const parent = useThree(state => state.gl.domElement.parentElement);
    const portal = useMemo(() => ({ current: parent! }), [parent]);

    return <Html {...props} portal={portal} />;
}
