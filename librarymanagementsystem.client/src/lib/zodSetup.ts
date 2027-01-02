// Zod speeds up validation by building code from text, and tries it first to see whether it may. The site's
// Content-Security-Policy forbids that (see SecurityHeaders on the server), so tell it not to try. Import this before
// anything that creates a schema.
import { z } from 'zod';

z.config({ jitless: true });
