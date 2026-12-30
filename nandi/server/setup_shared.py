"""Ek baar: kisi doosre app ke database me Nandi ka alag schema aur kam-adhikaar wala login banata hai.

ADMIN_DATABASE_URL (database owner) sirf isi script ko chahiye. Iske baad use server ke environment se hata dein.
DATABASE_URL: postgresql://nandi_app:PASSWORD@HOST/DB?options=-csearch_path%3Dnandi
"""
import os

import psycopg
from psycopg import sql
from psycopg.conninfo import conninfo_to_dict

if __name__ == "__main__":
    pw = conninfo_to_dict(os.environ["DATABASE_URL"])["password"]
    with psycopg.connect(os.environ["ADMIN_DATABASE_URL"]) as c:
        if not c.execute("SELECT 1 FROM pg_roles WHERE rolname = 'nandi_app'").fetchone():
            c.execute("CREATE ROLE nandi_app LOGIN")
        c.execute(sql.SQL("ALTER ROLE nandi_app PASSWORD {}").format(sql.Literal(pw)))
        c.execute("CREATE SCHEMA IF NOT EXISTS nandi")
        c.execute("GRANT USAGE, CREATE ON SCHEMA nandi TO nandi_app")
        n = c.execute("""SELECT count(*) AS n FROM pg_tables WHERE schemaname = 'public'
                         AND has_table_privilege('nandi_app', format('%I.%I', schemaname, tablename), 'SELECT')""").fetchone()[0]
        if n:
            raise SystemExit(f"nandi_app ko public ki {n} tables dikh rahi hain. Roka gaya.")
    print("Nandi ka schema taiyar hai. Doosre app ki tables nandi_app ko nahi dikhti.")
