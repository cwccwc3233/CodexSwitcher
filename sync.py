import os, sys, json, sqlite3, copy, time, contextlib, msvcrt
from pathlib import Path

base = Path(os.environ["LOCALAPPDATA"]) / "CodexProfilesCN"
home = Path.home() / ".codex"
db = ".codex-global-state.sqlite"
js = ".codex-global-state.json"
P = "local-projects"
A = "thread-project-assignments"
N = "projectless-thread-ids"
H = "thread-project-membership-host-ids"
M = "app-server-project-id-by-legacy-project-id-by-host"
O = "project-order"
keys = [P, A, N, H, M, O]


def enc(x):
    return json.dumps(x, ensure_ascii=False, separators=(",", ":"))


def put(f, obj):
    t = f.with_suffix(".tmp-" + str(os.getpid()))
    with t.open("w", encoding="utf8") as h:
        h.write(enc(obj))
        h.flush()
        os.fsync(h.fileno())
    os.replace(t, f)


def read(c):
    return {
        k: json.loads(v)
        for k, v in c.execute(
            "select key,value from settings where scope='global' and key in (?,?,?,?,?,?)",
            keys,
        )
    }


def merge(rows, state):
    vals = {}
    conf = {}
    before = state.setdefault("baseline", {})
    past = state.setdefault("previous", {})

    def offer(k, i, x):
        vals.setdefault(k, {})[i] = x

    for i, (folder, r) in enumerate(rows):
        for pid, x in r.get(P, {}).items():
            if not x.get("rootPaths"):
                continue
            for fld in ["name", "rootPaths"]:
                if fld in x:
                    offer(fld + ":" + pid, i, x[fld])
            mid = r.get(M, {}).get("local:" + str(folder), {}).get(pid)
            if mid:
                offer("map:" + pid, i, mid)
        for tid, x in r.get(A, {}).items():
            if x.get("projectKind") == "local" and x.get("projectId") in r.get(P, {}):
                offer("chat:" + tid, i, x["projectId"])
        for tid in r.get(N, []):
            if tid not in r.get(A, {}):
                offer("chat:" + tid, i, "")

    def choose(k, d):
        unique = []
        for x in d.values():
            if x not in unique:
                unique.append(x)
        changes = [x for x in unique if k not in before or x != before[k]]
        if len(unique) == 1:
            result = unique[0]
        elif len(changes) == 1 and changes[0] not in past.get(k, []):
            result = changes[0]
        else:
            conf[k] = d
            return None
        if k in before and result != before[k]:
            past[k] = ([before[k]] + past.get(k, []))[:12]
        before[k] = result
        return result

    picks = {k: choose(k, d) for k, d in vals.items()}
    ids = [k[5:] for k in vals if k.startswith("name:")]
    common = (
        set.intersection(*(set(r.get(O, [])) for _, r in rows if r.get(O)))
        if any(r.get(O) for _, r in rows)
        else set()
    )
    orderdata = {
        i: [k for k in r.get(O, []) if k in common]
        for i, (_, r) in enumerate(rows)
        if r.get(O)
    }
    oldorder = state.get("order", [])
    if orderdata:
        before["order"] = [k for k in oldorder if k in common]
        seq = choose("order", orderdata)
    else:
        seq = []
    extras = list(
        dict.fromkeys(
            k for _, r in rows for k in r.get(O, []) if k not in common and k in ids
        )
    )
    if seq is not None:
        seq = list(
            dict.fromkeys(
                [k for k in extras if k not in oldorder]
                + seq
                + [k for k in extras if k in oldorder]
                + ids
            )
        )
        state["order"] = seq
    for folder, r in rows:
        projs = r.setdefault(P, {})
        for pid in ids:
            name = picks["name:" + pid]
            roots = picks.get("rootPaths:" + pid)
            if name is None or roots is None:
                continue
            sources = [x[P][pid] for _, x in rows if pid in x.get(P, {})]
            obj = projs.setdefault(pid, {"id": pid})
            obj.update(name=name, rootPaths=roots)
            for attr in ("createdAt", "updatedAt"):
                dates = [v[attr] for v in sources if isinstance(v.get(attr), int)]
                if dates:
                    obj[attr] = (min if attr == "createdAt" else max)(dates)
            mid = picks.get("map:" + pid)
            if mid:
                r.setdefault(M, {}).setdefault("local:" + str(folder), {})[pid] = mid
        if seq is not None:
            r[O] = list(dict.fromkeys([k for k in seq if k in projs] + r.get(O, [])))
        a = r.setdefault(A, {})
        none = r.setdefault(N, [])
        hosts = r.setdefault(H, {})
        for k, pid in picks.items():
            if not k.startswith("chat:") or pid is None:
                continue
            tid = k[5:]
            if tid in a and a[tid].get("projectKind") != "local":
                continue
            if pid == "":
                if tid in a:
                    a.pop(tid)
                    hosts.pop(tid, None)
                if tid not in none:
                    none.append(tid)
            elif pid in projs:
                a[tid] = {**a.get(tid, {}), "projectKind": "local", "projectId": pid}
                hosts[tid] = "local"
                if tid in none:
                    none.remove(tid)
    state["conflicts"] = conf
    return len(ids), len(conf)


def run(folders, live):
    vault = base / "TwoWay"
    vault.mkdir(parents=True, exist_ok=True)
    with contextlib.ExitStack() as stack:
        lock = stack.enter_context((vault / "sync.lock").open("a+b"))
        lock.seek(0)
        msvcrt.locking(lock.fileno(), msvcrt.LK_LOCK, 1)
        sf = vault / "baseline.json"
        state = json.loads(sf.read_text("utf8")) if sf.exists() else {}
        rows = []
        handles = []
        for i, f in folders:
            if f.resolve() != f:
                raise RuntimeError("Unexpected directory")
            c = None
            raw = None
            if (f / db).exists():
                c = sqlite3.connect((f / db).as_uri() + "?mode=rw", uri=True, timeout=2)
                stack.callback(c.close)
                c.execute("begin immediate")
                r = read(c)
            else:
                if i in live:
                    continue
                raw = (f / js).read_bytes() if (f / js).exists() else b"{}"
                r = json.loads(raw)
            rows.append((f, r))
            handles.append((i, c, raw, copy.deepcopy(r)))
        if not rows:
            return
        n, bad = merge(rows, state)
        changed = 0
        for (f, r), (i, c, raw, old) in zip(rows, handles):
            if old == r:
                continue
            backup = vault / ("Profile" + str(i))
            backup.mkdir(exist_ok=True)
            put(
                backup / (str(time.time_ns()) + ".json"),
                {k: old[k] for k in keys if k in old},
            )
            for outdated in sorted(backup.glob("*.json"))[:-50]:
                outdated.unlink()
            if c:
                for k in keys:
                    if r.get(k) != old.get(k):
                        c.execute(
                            "insert or replace into settings(scope,key,value) values('global',?,?)",
                            (k, enc(r[k])),
                        )
                if read(c) != r:
                    raise RuntimeError("Verification failed")
            else:
                if (f / db).exists() or (
                    (f / js).read_bytes() if (f / js).exists() else b"{}"
                ) != raw:
                    raise RuntimeError("Concurrent change")
                put(f / js, r)
            changed += 1
        for _, c, _, _ in handles:
            if c:
                c.commit()
        if not sf.exists() or json.loads(sf.read_text("utf8")) != state:
            put(sf, state)
        print(n, bad, changed)


if __name__ == "__main__":
    live = set(map(int, filter(None, sys.argv[1].split(","))))
    folders = [(0, home)] + [
        (int(x.name[7:]), x / "Codex")
        for x in sorted(base.glob("Profile*"))
        if x.name[7:].isdigit() and int(x.name[7:]) > 0 and (x / "Codex").is_dir()
    ]
    run(folders, live)
