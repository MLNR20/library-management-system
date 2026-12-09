const SOURCE = 'https://commons.wikimedia.org/wiki/File:Ancientlibraryalex.jpg';

/** Where the library's name comes from: an engraving of the ancient one beside a short history. */
export function AlexandriaHistory() {
    return (
        <section id="alexandria" className="scroll-mt-16 border-b border-base-300" aria-labelledby="alexandria-heading">
            <div className="mx-auto grid max-w-6xl items-center gap-8 px-4 py-16 md:grid-cols-2 md:gap-12">
                {/* The picture is public/alexandria-library.jpg. */}
                <figure>
                    <img
                        src="/alexandria-library.jpg"
                        alt="Engraving of scholars among shelves of scrolls in the ancient Library of Alexandria"
                        width={960}
                        height={976}
                        loading="lazy"
                        className="h-auto w-full rounded-box shadow-md"
                    />
                    <figcaption className="mt-2 text-xs opacity-60">
                        <a href={SOURCE} className="link link-hover" target="_blank" rel="noreferrer">
                            Engraving by O. Von Corven, 19th century, public domain
                        </a>
                    </figcaption>
                </figure>
                <div>
                    <h2 id="alexandria-heading" className="text-4xl font-bold text-primary">
                        Alexandria
                    </h2>
                    <p className="mt-4 text-lg opacity-80">
                        Founded in Egypt in the third century BC under the Ptolemies, the Great Library of Alexandria set
                        out to gather the knowledge of the known world on papyrus scrolls. Callimachus compiled one of the
                        first library catalogues there, and Eratosthenes, one of its head librarians, worked out the size
                        of the Earth.
                    </p>
                    <p className="mt-4 text-lg opacity-80">
                        It was not lost in a single night: it declined over centuries of conflict, fire and neglect. In 2002
                        Egypt opened the Bibliotheca Alexandrina in the same city. Our library borrows the name, and the
                        idea behind it: knowledge kept in order, so that anyone can find it.
                    </p>
                </div>
            </div>
        </section>
    );
}
