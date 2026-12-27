import sync as b, tempfile, sqlite3, copy, json
from pathlib import Path

tmp = tempfile.TemporaryDirectory()
b.base = Path(tmp.name)
folders = [(i, b.base / str(i)) for i in range(3)]


def read(i):
    with sqlite3.connect(folders[i][1] / b.db) as c:
        return b.read(c)


def save(i, r):
    with sqlite3.connect(folders[i][1] / b.db) as c:
        c.execute(
            "create table if not exists settings(scope,key,value,primary key(scope,key))"
        )
        for k, v in r.items():
            c.execute(
                "insert or replace into settings values('global',?,?)", (k, b.enc(v))
            )


def project(k):
    return dict(name=k, rootPaths=["D:/" + k], id=k)


for i, f in folders:
    f.mkdir()
    save(i, {b.P: {"one": dict(project("one"), chatGptBacking=str(i))}, b.O: ["one"]})


def run():
    b.run(folders, set())


run()
for i, key in [(0, "alpha"), (1, "beta")]:
    r = read(i)
    r[b.P][key] = project(key)
    r[b.O].insert(0, key)
    r[b.A][key] = dict(projectKind="local", projectId=key)
    save(i, r)
run()
for i in range(3):
    r = read(i)
    assert (
        len(r[b.P]) == 3
        and len(r[b.A]) == 2
        and r[b.P]["one"]["chatGptBacking"] == str(i)
    )
r = read(1)
r[b.P]["one"]["name"] = "renamed"
r[b.A]["alpha"]["projectId"] = "beta"
save(1, r)
r = read(2)
r[b.P]["one"]["rootPaths"] = ["D:/changed"]
save(2, r)
run()
assert all(
    read(i)[b.P]["one"]["name"] == "renamed"
    and read(i)[b.P]["one"]["rootPaths"] == ["D:/changed"]
    and read(i)[b.A]["alpha"]["projectId"] == "beta"
    for i in range(3)
)
for i in range(2):
    r = read(i)
    r[b.P]["one"]["name"] = "conflict" + str(i)
    save(i, r)
run()
run()
for i in range(2):
    assert read(i)[b.P]["one"]["name"] == "conflict" + str(i)
import gc

gc.collect()
tmp.cleanup()
print("PASS")
