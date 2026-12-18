import os
import sqlite3

db_path = os.path.join(
    os.environ["LOCALAPPDATA"],
    "NOVA Live",
    "nova.db"
)

if not os.path.exists(db_path):
    print(f"Database does not exist at: {db_path}")
    exit(0)

conn = sqlite3.connect(db_path)
cur = conn.cursor()

tables = [r[0] for r in cur.execute("SELECT name FROM sqlite_master WHERE type='table'").fetchall()]
print(f"Tables in nova.db: {tables}")

for t in tables:
    count = cur.execute(f"SELECT COUNT(*) FROM {t}").fetchone()[0]
    print(f"Table '{t}' count: {count}")
    if count > 0 and count <= 20:
        rows = cur.execute(f"SELECT * FROM {t}").fetchall()
        for r in rows:
            print(f"  {r}")
