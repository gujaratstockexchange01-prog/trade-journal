"""Hosting par start: schema banao, phir app ko sirf kam-adhikaar wale journal_app role se chalao."""
import os

from psycopg.conninfo import make_conninfo

from . import db

if __name__ == "__main__":
    db.migrate()
    os.environ["DATABASE_URL"] = make_conninfo(os.environ.pop("ADMIN_DATABASE_URL"), user="journal_app",
                                               password=os.environ.pop("APP_DB_PASSWORD"))
    os.execvp("uvicorn", ["uvicorn", "app.main:app", "--host", "0.0.0.0", "--port", os.environ.get("PORT", "8000"),
                          "--no-access-log", "--proxy-headers", "--forwarded-allow-ips", "*"])
