import { NativeContext, Selection, TlsOptions } from "./context";
import { NativeSocket } from "./socket";
import { Turns, interruptible } from "./turns";
import { Waiters } from "../streams/wait";

export { TlsOptions } from "./context";

export declare class NativeSession implements ImplicitlyCopyable {
    private constructor();
}

declare function tlsSession(context: NativeContext, socket: NativeSocket, pause: boolean): NativeSession;
declare function tlsName(session: NativeSession, identity: string, sni: string): void;
declare function tlsHandshake(session: NativeSession): Task<string | null>;
declare function tlsSelect(session: NativeSession, context: NativeContext): Task<void>;
declare function tlsReject(session: NativeSession): void;
declare function tlsRead(session: NativeSession, size: uint32): Task<uint8[] | null>;
declare function tlsWrite(session: NativeSession, data: owned<uint8[]>): Task<void>;
declare function tlsShutdown(session: NativeSession): Task<void>;
declare function tlsNotify(session: NativeSession): void;
export declare function tlsIdle(session: NativeSession): boolean;
export declare function tlsAuthorized(session: NativeSession): boolean;
export declare function tlsAlpn(session: NativeSession): string;

export class Secure {
    readonly session: NativeSession;
    readonly writing: Turns;

    constructor(socket: NativeSocket, session: NativeSession, retired: Shared<Atomic<boolean>>) {
        this.session = session;
        this.writing = new Turns();
    }
}

export function startSecure(socket: NativeSocket, options: TlsOptions, retired: Shared<Atomic<boolean>>): Shared<Secure> {
    const session = tlsSession(options.context, socket, options.selector !== null);
    if (!options.identity.isEmpty) tlsName(session, options.identity, options.sni);
    return new Shared<Secure>(new Secure(socket, session, retired));
}

export async function establish(
    secure: owned<Shared<Secure>>, options: owned<TlsOptions>, abort: owned<Waiters>, closed: owned<Shared<Atomic<boolean>>>
): Task<void> {
    const session = secure.value.session;
    const name = await tlsHandshake(session);
    if (name === null) return;
    try {
        const selector = copy(options.selector);
        if (selector === null) throw new Error("ERR_TLS_INVALID_STATE: Missing TLS selector");
        const offered: string[] = [];
        const answer = selector.value.select(name, offered);
        const chosen = await interruptible<Selection>(move(answer), copy(abort), copy(closed));
        await tlsSelect(session, chosen.context);
    } catch (error) {
        tlsReject(session);
        throw move(error);
    }
}

export function readSecure(secure: owned<Shared<Secure>>, count: uint32): Task<uint8[] | null> {
    return tlsRead(secure.value.session, count);
}

export function writeSecure(secure: owned<Shared<Secure>>, data: owned<uint8[]>): Task<void> {
    return tlsWrite(secure.value.session, move(data));
}

export function notify(secure: Shared<Secure>): void {
    tlsNotify(secure.value.session);
}

export async function closeSecure(secure: owned<Shared<Secure>>): Task<boolean> {
    await tlsShutdown(secure.value.session);
    return true;
}
