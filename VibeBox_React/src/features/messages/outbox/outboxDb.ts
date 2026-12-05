import type { PendingMessage } from "@/features/messages/outbox/types";

// Messages waiting to be sent are kept in IndexedDB (files included, as Blobs), so neither a
// network failure nor a page reload loses them.
const DB_NAME = "vibebox-outbox";
const STORE = "pendingMessages";

let dbPromise: Promise<IDBDatabase> | null = null;

function openDb(): Promise<IDBDatabase> {
    dbPromise ??= new Promise((resolve, reject) => {
        const request = indexedDB.open(DB_NAME, 1);

        request.onupgradeneeded = () => {
            request.result.createObjectStore(STORE, { keyPath: "clientMessageId" });
        };
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => {
            dbPromise = null;
            reject(request.error);
        };
    });

    return dbPromise;
}

async function run<T>(
    mode: IDBTransactionMode,
    action: (store: IDBObjectStore) => IDBRequest<T>,
): Promise<T> {
    const db = await openDb();

    return new Promise((resolve, reject) => {
        const transaction = db.transaction(STORE, mode);
        const request = action(transaction.objectStore(STORE));

        transaction.oncomplete = () => resolve(request.result);
        transaction.onerror = () => reject(transaction.error);
        transaction.onabort = () => reject(transaction.error);
    });
}

export const outboxDb = {
    async getAll(userId: string): Promise<PendingMessage[]> {
        const items = await run("readonly", (store) =>
            store.getAll() as IDBRequest<PendingMessage[]>,
        );

        return items
            .filter((item) => item.userId === userId)
            .sort((a, b) => a.createdAt - b.createdAt);
    },

    put(item: PendingMessage): Promise<IDBValidKey> {
        return run("readwrite", (store) => store.put(item));
    },

    remove(clientMessageId: string): Promise<undefined> {
        return run("readwrite", (store) => store.delete(clientMessageId));
    },
};
