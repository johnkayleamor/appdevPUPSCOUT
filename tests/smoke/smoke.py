#!/usr/bin/env python3
"""Runtime smoke checks for PUPSCOUT.

Safety rules:
- The source database is opened read-only and copied with SQLite's backup API.
- The app is always started against a temporary database copy.
- All account emails, passwords, and the source DB path come from environment
  variables. No credentials or email addresses are embedded in this file.

Required environment variables:
  SMOKE_STUDENT_EMAIL
  SMOKE_STUDENT_PASSWORD
  SMOKE_ADMIN_EMAIL
  SMOKE_ADMIN_PASSWORD
  SMOKE_UNKNOWN_EMAIL

Optional:
  SMOKE_SOURCE_DB       Path to the source app.db (default: repo app.db)
  SMOKE_PORT            Main app port (default: 5099)
  SMOKE_SMTP_PORT       SMTP app port (default: 5100)
  SMOKE_KEEP_TEMP       Set to 1 to keep temp files/logs
"""

from __future__ import annotations

import base64
import datetime as _dt
import hashlib
import html
import http.client
import json
import os
import re
import socket
import sqlite3
import statistics
import struct
import subprocess
import sys
import tempfile
import threading
import time
import urllib.parse
import uuid
from dataclasses import dataclass
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
DEFAULT_DLL = REPO_ROOT / "bin" / "Debug" / "net10.0" / "appdevPUPSCOUT.dll"

STUDENT_EMAIL = ""
STUDENT_PASSWORD = ""
ADMIN_EMAIL = ""
ADMIN_PASSWORD = ""
UNKNOWN_EMAIL = ""
STUDENT_DOMAIN = ""


class SmokeError(RuntimeError):
    pass


def require_env(name: str) -> str:
    value = os.environ.get(name, "").strip()
    if not value:
        raise SmokeError(f"missing required environment variable {name}")
    return value


def mask_email(email: str) -> str:
    if not email:
        return "<empty>"
    at = email.find("@")
    if at <= 0:
        return "***"
    if at == 1:
        return "***" + email[at:]
    return email[0] + "***" + email[at:]


def utc_text(offset_seconds: int) -> str:
    value = _dt.datetime.now(_dt.timezone.utc) + _dt.timedelta(seconds=offset_seconds)
    return value.strftime("%Y-%m-%d %H:%M:%S.") + f"{value.microsecond:06d}0+00:00"


def sqlite_query(db_path: Path, sql: str, params: tuple = ()) -> list[dict]:
    with sqlite3.connect(str(db_path)) as conn:
        conn.row_factory = sqlite3.Row
        return [dict(row) for row in conn.execute(sql, params).fetchall()]


def table_exists(db_path: Path, table: str) -> bool:
    rows = sqlite_query(
        db_path,
        "SELECT COUNT(*) AS n FROM sqlite_master WHERE type='table' AND name=?",
        (table,),
    )
    return rows[0]["n"] > 0


def sqlite_execute(db_path: Path, sql: str, params: tuple = ()) -> None:
    with sqlite3.connect(str(db_path)) as conn:
        conn.execute(sql, params)
        conn.commit()


def sqlite_insert(db_path: Path, sql: str, params: tuple = ()) -> int:
    with sqlite3.connect(str(db_path)) as conn:
        cursor = conn.execute(sql, params)
        conn.commit()
        return int(cursor.lastrowid)


def backup_database(source: Path, destination: Path) -> None:
    uri = f"file:{source.as_posix()}?mode=ro"
    source_conn = sqlite3.connect(uri, uri=True)
    destination_conn = sqlite3.connect(str(destination))
    try:
        source_conn.backup(destination_conn)
    finally:
        destination_conn.close()
        source_conn.close()


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


@dataclass
class Response:
    status: int
    reason: str
    headers: dict[str, list[str]]
    body: bytes
    url: str
    elapsed: float

    @property
    def text(self) -> str:
        return self.body.decode("utf-8", errors="replace")

    def header(self, name: str) -> str:
        values = self.headers.get(name.lower())
        return values[0] if values else ""


class Session:
    def __init__(self, host: str, port: int):
        self.host = host
        self.port = port
        self.cookies: dict[str, str] = {}

    def _one(self, method: str, path: str, body: bytes | None, extra_headers: dict[str, str] | None) -> Response:
        conn = http.client.HTTPConnection(self.host, self.port, timeout=30)
        headers = {
            "User-Agent": "pupscout-smoke",
            "Accept": "text/html,application/xhtml+xml",
            "Connection": "close",
        }
        if self.cookies:
            headers["Cookie"] = "; ".join(f"{name}={value}" for name, value in self.cookies.items())
        if extra_headers:
            headers.update(extra_headers)

        started = time.perf_counter()
        try:
            conn.request(method, path, body=body, headers=headers)
            raw = conn.getresponse()
            data = raw.read()
            elapsed = time.perf_counter() - started
            response_headers: dict[str, list[str]] = {}
            for name, value in raw.getheaders():
                response_headers.setdefault(name.lower(), []).append(value)
            for cookie in response_headers.get("set-cookie", []):
                pair = cookie.split(";", 1)[0]
                if "=" in pair:
                    name, value = pair.split("=", 1)
                    self.cookies[name] = value
            return Response(raw.status, raw.reason, response_headers, data, path, elapsed)
        finally:
            conn.close()

    def request(
        self,
        method: str,
        path: str,
        body: bytes | None = None,
        extra_headers: dict[str, str] | None = None,
        follow: bool = False,
        max_redirects: int = 8,
    ) -> Response:
        response = self._one(method, path, body, extra_headers)
        redirects = 0
        while follow and response.status in (301, 302, 303, 307, 308) and redirects < max_redirects:
            location = response.header("location")
            if not location:
                break
            parsed = urllib.parse.urlsplit(location)
            if parsed.scheme or parsed.netloc:
                if parsed.hostname != self.host or parsed.port != self.port:
                    break
                next_path = parsed.path or "/"
                if parsed.query:
                    next_path += "?" + parsed.query
            else:
                next_path = location
            next_method = "GET" if response.status in (301, 302, 303) else method
            response = self._one(next_method, next_path, None if next_method == "GET" else body, None)
            redirects += 1
        return response

    def get(self, path: str, follow: bool = False) -> Response:
        return self.request("GET", path, follow=follow)

    def post_form(self, path: str, fields: dict[str, str], follow: bool = False) -> Response:
        body = urllib.parse.urlencode(fields).encode("utf-8")
        return self.request(
            "POST",
            path,
            body=body,
            extra_headers={"Content-Type": "application/x-www-form-urlencoded"},
            follow=follow,
        )

    def post_multipart(
        self,
        path: str,
        fields: dict[str, str],
        files: list[tuple[str, str, bytes, str]],
        follow: bool = False,
    ) -> Response:
        boundary = "----pupscout-" + uuid.uuid4().hex
        chunks: list[bytes] = []
        for name, value in fields.items():
            chunks.append(
                f'--{boundary}\r\nContent-Disposition: form-data; name="{name}"\r\n\r\n{value}\r\n'.encode("utf-8")
            )
        for name, filename, content, content_type in files:
            chunks.append(
                (
                    f'--{boundary}\r\nContent-Disposition: form-data; name="{name}"; filename="{filename}"\r\n'
                    f"Content-Type: {content_type}\r\n\r\n"
                ).encode("utf-8")
            )
            chunks.append(content)
            chunks.append(b"\r\n")
        chunks.append(f"--{boundary}--\r\n".encode("utf-8"))
        return self.request(
            "POST",
            path,
            body=b"".join(chunks),
            extra_headers={"Content-Type": f"multipart/form-data; boundary={boundary}"},
            follow=follow,
        )


def extract_token(page: str) -> str:
    patterns = (
        r'name="__RequestVerificationToken"[^>]*value="([^"]+)"',
        r'value="([^"]+)"[^>]*name="__RequestVerificationToken"',
    )
    for pattern in patterns:
        match = re.search(pattern, page, re.IGNORECASE | re.DOTALL)
        if match:
            return html.unescape(match.group(1))
    raise SmokeError("anti-forgery token not found")


def normalize_body(page: str, email: str) -> str:
    for value in (
        email,
        html.escape(email),
        urllib.parse.quote(email, safe=""),
        urllib.parse.quote_plus(email),
    ):
        page = page.replace(value, "<EMAIL>")

    def normalize_token_input(match: re.Match) -> str:
        tag = match.group(0)
        return re.sub(r'value="[^"]*"', 'value="<TOKEN>"', tag, flags=re.IGNORECASE)

    page = re.sub(
        r'<input[^>]*name="__RequestVerificationToken"[^>]*>',
        normalize_token_input,
        page,
        flags=re.IGNORECASE | re.DOTALL,
    )
    page = re.sub(r'nonce="[^"]*"', 'nonce="<NONCE>"', page, flags=re.IGNORECASE)
    return page


def stable_headers(response: Response) -> dict[str, str]:
    keys = (
        "content-type",
        "content-length",
        "cache-control",
        "pragma",
        "expires",
        "x-content-type-options",
        "x-frame-options",
        "referrer-policy",
        "strict-transport-security",
        "content-security-policy",
    )
    result: dict[str, str] = {}
    for key in keys:
        value = response.header(key)
        if value:
            value = re.sub(r"nonce-[^;]+", "nonce-<NONCE>", value, flags=re.IGNORECASE)
            result[key] = value
    return result


def wait_for_http(session: Session, timeout: float = 30.0) -> None:
    deadline = time.time() + timeout
    last_error: Exception | None = None
    while time.time() < deadline:
        try:
            session.get("/", follow=False)
            return
        except Exception as exc:  # noqa: BLE001 - readiness probe
            last_error = exc
            time.sleep(0.2)
    raise SmokeError(f"app did not start: {last_error}")


def start_app(
    db_path: Path,
    work_dir: Path,
    log_path: Path,
    port: int,
    email_mode: str,
    smtp_port: int,
) -> tuple[subprocess.Popen, object]:
    environment = os.environ.copy()
    environment.update(
        {
            "ASPNETCORE_ENVIRONMENT": "Smoke",
            "ASPNETCORE_URLS": f"http://127.0.0.1:{port}",
            "ConnectionStrings__DefaultConnection": f"Data Source={db_path};Cache=Shared",
            "Email__Mode": email_mode,
            "Email__Host": "127.0.0.1",
            "Email__Port": str(smtp_port),
            "Email__UseStartTls": "false",
            "Email__SenderAddress": STUDENT_EMAIL,
            "Email__SenderName": "Smoke",
            "Email__Username": "",
            "Email__Password": "",
            "Registration__AllowedEmailDomains__0": STUDENT_DOMAIN,
            "Otp__MinRequestSeconds": "0",
            "Otp__DailyEmailCap": "1000",
            "Otp__DailyIpCap": "1000",
            "Otp__BurstIpLimit": "1000",
            "Otp__BurstWindowMinutes": "1",
            "Otp__MaxAttempts": "5",
            "Otp__ExpiryMinutes": "10",
            "Otp__CleanupAgeDays": "2",
            "Priority__OpenReportThreshold": "3",
            "Support__AppealContact": STUDENT_EMAIL,
            "Bootstrap__AdminEmail": "",
            "DOTNET_NOLOGO": "1",
        }
    )
    log_file = log_path.open("w", encoding="utf-8")
    process = subprocess.Popen(
        ["dotnet", str(DEFAULT_DLL), "--contentRoot", str(REPO_ROOT)],
        cwd=str(work_dir),
        env=environment,
        stdout=log_file,
        stderr=subprocess.STDOUT,
        text=True,
    )
    return process, log_file


def stop_app(process: subprocess.Popen, log_file: object) -> None:
    if process.poll() is None:
        process.terminate()
        try:
            process.wait(timeout=10)
        except subprocess.TimeoutExpired:
            process.kill()
            process.wait()
    try:
        log_file.close()
    except Exception:
        pass


def read_log(path: Path) -> str:
    if not path.exists():
        return ""
    return path.read_text(encoding="utf-8", errors="replace")


def get_user(db_path: Path, email: str) -> dict:
    rows = sqlite_query(
        db_path,
        "SELECT Id, Email, LockoutEnd, IsDeactivated, EmailConfirmed FROM AspNetUsers WHERE lower(Email)=lower(?)",
        (email,),
    )
    if not rows:
        raise SmokeError(f"user not found: {mask_email(email)}")
    return rows[0]


def create_location(db_path: Path, label: str, active: bool) -> dict:
    token = uuid.uuid4().hex[:8]
    building_id = sqlite_insert(db_path, "INSERT INTO Buildings (Name) VALUES (?)", (f"Smoke Building {token}",))
    floor_id = sqlite_insert(
        db_path,
        "INSERT INTO Floors (Name, BuildingId) VALUES (?, ?)",
        (f"Smoke Floor {token}", building_id),
    )
    room_id = sqlite_insert(
        db_path,
        "INSERT INTO Rooms (Name, IsActive, FloorId) VALUES (?, ?, ?)",
        (f"Smoke Room {label} {token}", 1 if active else 0, floor_id),
    )
    equipment_name = f"Smoke Equipment {label} {token}"
    equipment_id = sqlite_insert(
        db_path,
        "INSERT INTO Equipment (Name, RoomId, IsSafetyHazard) VALUES (?, ?, 0)",
        (equipment_name, room_id),
    )
    return {
        "building_id": building_id,
        "floor_id": floor_id,
        "room_id": room_id,
        "equipment_id": equipment_id,
        "equipment_name": equipment_name,
        "active": active,
    }


def identity_password_hash(password: str) -> str:
    salt = os.urandom(16)
    subkey = hashlib.pbkdf2_hmac("sha256", password.encode("utf-8"), salt, 100_000, 32)
    header = struct.pack(">BIII", 0x01, 1, 100_000, len(salt))
    return base64.b64encode(header + salt + subkey).decode("ascii")


def prepare_user(db_path: Path, user_id: str, password: str, role: str) -> None:
    role_rows = sqlite_query(db_path, "SELECT Id FROM AspNetRoles WHERE Name=?", (role,))
    if not role_rows:
        raise SmokeError(f"role not found in source database: {role}")
    role_id = role_rows[0]["Id"]

    sqlite_execute(
        db_path,
        "UPDATE AspNetUsers SET PasswordHash=?, IsDeactivated=0, EmailConfirmed=1, LockoutEnabled=1, AccessFailedCount=0, LockoutEnd=NULL WHERE Id=?",
        (identity_password_hash(password), user_id),
    )
    sqlite_execute(db_path, "DELETE FROM AspNetUserRoles WHERE UserId=?", (user_id,))
    sqlite_execute(
        db_path,
        "INSERT INTO AspNetUserRoles (UserId, RoleId) VALUES (?, ?)",
        (user_id, role_id),
    )


def create_smoke_user(db_path: Path, email: str, password: str, role: str) -> dict:
    user_id = str(uuid.uuid4())
    normalized_email = email.strip().upper()
    sqlite_execute(
        db_path,
        "INSERT INTO AspNetUsers "
        "(Id, UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed, PasswordHash, "
        "SecurityStamp, ConcurrencyStamp, PhoneNumber, PhoneNumberConfirmed, TwoFactorEnabled, "
        "LockoutEnd, LockoutEnabled, AccessFailedCount, IsDeactivated, Availability, LastAssignedAt, MaxOpenTickets) "
        "VALUES (?, ?, ?, ?, ?, 1, '', ?, ?, NULL, 0, 0, NULL, 1, 0, 0, 0, NULL, NULL)",
        (
            user_id,
            email,
            normalized_email,
            email,
            normalized_email,
            uuid.uuid4().hex.upper(),
            str(uuid.uuid4()),
        ),
    )
    prepare_user(db_path, user_id, password, role)
    return {"Id": user_id, "Email": email}


def login(session: Session, email: str, password: str) -> None:
    page = session.get("/Identity/Account/Login")
    token = extract_token(page.text)
    response = session.post_form(
        "/Identity/Account/Login",
        {
            "Input.Email": email,
            "Input.Password": password,
            "Input.RememberMe": "false",
            "__RequestVerificationToken": token,
        },
        follow=True,
    )
    if "/Identity/Account/Login" in response.url or response.status != 200:
        raise SmokeError(f"login failed for {mask_email(email)}: status={response.status} url={response.url}")
    if "Invalid login attempt" in response.text:
        raise SmokeError(f"login rejected for {mask_email(email)}")


def get_token(session: Session, path: str) -> str:
    response = session.get(path)
    if response.status != 200:
        raise SmokeError(f"GET {path} returned {response.status}")
    return extract_token(response.text)


def measure_registration(session: Session, email: str) -> Response:
    token = get_token(session, "/Identity/Account/Register")
    return session.post_form(
        "/Identity/Account/Register",
        {
            "Input.Email": email,
            "Input.Role": "Student",
            "Input.Password": STUDENT_PASSWORD,
            "Input.ConfirmPassword": STUDENT_PASSWORD,
            "Input.Code": "",
            "__RequestVerificationToken": token,
        },
        follow=False,
    )


def measure_forgot(session: Session, email: str) -> Response:
    token = get_token(session, "/Identity/Account/ForgotPassword")
    return session.post_form(
        "/Identity/Account/ForgotPassword",
        {
            "Input.Email": email,
            "__RequestVerificationToken": token,
        },
        follow=False,
    )


def summarize_registration(responses: list[Response], email: str) -> dict:
    normalized = [normalize_body(response.text, email) for response in responses]
    body = normalized[-1]
    return {
        "statuses": sorted({response.status for response in responses}),
        "redirects": sorted({response.header("location") for response in responses}),
        "headers": stable_headers(responses[-1]),
        "body_sha256s": sorted({hashlib.sha256(item.encode("utf-8")).hexdigest() for item in normalized}),
        "body_length": len(body),
        "message_present": all("If eligible, a verification code has been sent" in item for item in normalized),
        "timings_ms": [round(response.elapsed * 1000, 1) for response in responses],
        "median_ms": round(statistics.median(response.elapsed * 1000 for response in responses), 1),
    }


def summarize_forgot(responses: list[Response], email: str) -> dict:
    def normalize_location(location: str) -> str:
        for value in (email, html.escape(email), urllib.parse.quote(email, safe=""), urllib.parse.quote_plus(email)):
            location = location.replace(value, "<EMAIL>")
        return location

    return {
        "statuses": sorted({response.status for response in responses}),
        "redirects": sorted({normalize_location(response.header("location")) for response in responses}),
        "headers": stable_headers(responses[-1]),
        "body_lengths": sorted({len(response.body) for response in responses}),
        "timings_ms": [round(response.elapsed * 1000, 1) for response in responses],
        "median_ms": round(statistics.median(response.elapsed * 1000 for response in responses), 1),
    }


def compare_measurements(known: dict, unknown: dict, label: str) -> tuple[bool, str]:
    problems: list[str] = []
    if known["statuses"] != unknown["statuses"]:
        problems.append(f"status {known['statuses']} vs {unknown['statuses']}")
    if known["redirects"] != unknown["redirects"]:
        problems.append(f"redirect {known['redirects']} vs {unknown['redirects']}")
    if known["headers"] != unknown["headers"]:
        problems.append("headers differ")
    if "body_sha256s" in known and known["body_sha256s"] != unknown["body_sha256s"]:
        problems.append("normalized body differs")
    if len(known.get("body_sha256s", [])) > 1:
        problems.append("known responses have unstable normalized bodies")
    if len(unknown.get("body_sha256s", [])) > 1:
        problems.append("unknown responses have unstable normalized bodies")
    if "body_length" in known and known["body_length"] != unknown["body_length"]:
        problems.append(f"body length {known['body_length']} vs {unknown['body_length']}")
    timing_delta = abs(known["median_ms"] - unknown["median_ms"])
    if timing_delta > 200:
        problems.append(f"median timing delta {timing_delta:.1f}ms > 200ms")

    evidence = (
        f"{label}: known={known['statuses']} {known['median_ms']}ms; "
        f"unknown={unknown['statuses']} {unknown['median_ms']}ms; "
        f"delta={timing_delta:.1f}ms"
    )
    return not problems, evidence + ("; " + "; ".join(problems) if problems else "")


def wait_for_lockout_cleared(db_path: Path, user_id: str, timeout: float = 10.0) -> bool:
    deadline = time.time() + timeout
    while time.time() < deadline:
        rows = sqlite_query(db_path, "SELECT LockoutEnd FROM AspNetUsers WHERE Id=?", (user_id,))
        if rows and rows[0]["LockoutEnd"] is None:
            return True
        time.sleep(0.2)
    return False


class CountingSmtpListener:
    def __init__(self) -> None:
        self._socket = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        self._socket.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        self._socket.bind(("127.0.0.1", 0))
        self._socket.listen(16)
        self.port = int(self._socket.getsockname()[1])
        self.count = 0
        self._stopped = False
        self._thread = threading.Thread(target=self._run, daemon=True)
        self._thread.start()

    def _run(self) -> None:
        self._socket.settimeout(0.5)
        while not self._stopped:
            try:
                connection, _ = self._socket.accept()
                self.count += 1
                connection.close()
            except socket.timeout:
                continue
            except OSError:
                break

    def close(self) -> None:
        self._stopped = True
        try:
            self._socket.close()
        except OSError:
            pass
        self._thread.join(timeout=2)


def ticket_form(
    location: dict,
    equipment_id: int,
    form_token: str,
    token: str,
    is_other: bool = False,
    other_name: str = "",
    urgency: str = "Low",
    urgency_reason: str = "",
    category: str = "Facility",
) -> dict:
    return {
        "Category": category,
        "BuildingId": str(location["building_id"]),
        "FloorId": str(location["floor_id"]),
        "RoomId": str(location["room_id"]),
        "EquipmentId": str(equipment_id),
        "IsOtherEquipment": "true" if is_other else "false",
        "OtherEquipmentName": other_name,
        "Description": "Smoke test ticket description with enough length.",
        "Urgency": urgency,
        "UrgencyReason": urgency_reason,
        "Source": "List",
        "FormToken": form_token,
        "__RequestVerificationToken": token,
    }


def main() -> int:
    global STUDENT_EMAIL, STUDENT_PASSWORD, ADMIN_EMAIL, ADMIN_PASSWORD, UNKNOWN_EMAIL, STUDENT_DOMAIN

    STUDENT_EMAIL = require_env("SMOKE_STUDENT_EMAIL")
    STUDENT_PASSWORD = require_env("SMOKE_STUDENT_PASSWORD")
    ADMIN_EMAIL = require_env("SMOKE_ADMIN_EMAIL")
    ADMIN_PASSWORD = require_env("SMOKE_ADMIN_PASSWORD")
    UNKNOWN_EMAIL = require_env("SMOKE_UNKNOWN_EMAIL")

    if "@" not in STUDENT_EMAIL:
        raise SmokeError("SMOKE_STUDENT_EMAIL is not an email address")
    STUDENT_DOMAIN = STUDENT_EMAIL.rsplit("@", 1)[1]

    source_db = Path(os.environ.get("SMOKE_SOURCE_DB", str(REPO_ROOT / "app.db"))).resolve()
    if not source_db.exists():
        raise SmokeError(f"source database not found: {source_db}")
    if not DEFAULT_DLL.exists():
        raise SmokeError(f"built app not found: {DEFAULT_DLL}; run dotnet build first")

    main_port = int(os.environ.get("SMOKE_PORT", "5099"))
    smtp_port = int(os.environ.get("SMOKE_SMTP_PORT", "5100"))
    keep_temp = os.environ.get("SMOKE_KEEP_TEMP") == "1"

    source_hash_before = sha256_file(source_db)
    temp_root = Path(tempfile.mkdtemp(prefix="pupscout-smoke-"))
    main_work = temp_root / "main"
    smtp_work = temp_root / "smtp"
    main_work.mkdir()
    smtp_work.mkdir()

    main_db = main_work / "smoke-main.db"
    smtp_db = smtp_work / "smoke-smtp.db"
    main_log = main_work / "app.log"
    smtp_log = smtp_work / "app.log"

    results: list[dict] = []

    def add(name: str, status: str, evidence: str, details: dict | None = None) -> None:
        row = {"check": name, "status": status, "evidence": evidence}
        if details is not None:
            row["details"] = details
        results.append(row)

    main_process = None
    main_log_file = None
    smtp_process = None
    smtp_log_file = None
    listener = None

    try:
        backup_database(source_db, main_db)
        backup_database(source_db, smtp_db)

        student = get_user(main_db, STUDENT_EMAIL)
        admin = get_user(main_db, ADMIN_EMAIL)
        unknown_rows = sqlite_query(
            main_db,
            "SELECT Id FROM AspNetUsers WHERE lower(Email)=lower(?)",
            (UNKNOWN_EMAIL,),
        )
        if unknown_rows:
            raise SmokeError("SMOKE_UNKNOWN_EMAIL already exists in the source database")

        prepare_user(main_db, student["Id"], STUDENT_PASSWORD, "Student")
        prepare_user(main_db, admin["Id"], ADMIN_PASSWORD, "Admin")
        prepare_user(smtp_db, student["Id"], STUDENT_PASSWORD, "Student")
        second_reporter = create_smoke_user(
            main_db,
            f"smoke-reporter-b-{uuid.uuid4().hex[:12]}@{STUDENT_DOMAIN}",
            STUDENT_PASSWORD,
            "Student",
        )
        third_reporter = create_smoke_user(
            main_db,
            f"smoke-reporter-c-{uuid.uuid4().hex[:12]}@{STUDENT_DOMAIN}",
            STUDENT_PASSWORD,
            "Student",
        )
        sqlite_execute(main_db, "UPDATE AspNetUsers SET LockoutEnd=? WHERE Id=?", (utc_text(-3600), student["Id"]))

        room_a = create_location(main_db, "A", True)
        room_b = create_location(main_db, "B", True)
        room_inactive = create_location(main_db, "Inactive", False)

        main_process, main_log_file = start_app(main_db, main_work, main_log, main_port, "Simulated", smtp_port)
        main_session = Session("127.0.0.1", main_port)
        wait_for_http(main_session)

        if wait_for_lockout_cleared(main_db, student["Id"]):
            cleanup_error = "suspension cleanup failed" in read_log(main_log).lower()
            if cleanup_error:
                add("M4 expired suspension cleanup", "FAIL", "LockoutEnd cleared but log contains 'Suspension cleanup failed'")
            else:
                add("M4 expired suspension cleanup", "PASS", "expired LockoutEnd cleared; no cleanup error in log")
        else:
            add("M4 expired suspension cleanup", "FAIL", "expired LockoutEnd was not cleared within 10s")

        login(main_session, STUDENT_EMAIL, STUDENT_PASSWORD)
        after_login = main_session.get("/Tickets/Create", follow=False)
        if after_login.status == 200 and "/Identity/Account/Suspended" not in after_login.url:
            add("M4 expired suspension does not block user", "PASS", f"GET /Tickets/Create -> {after_login.status}")
        else:
            add(
                "M4 expired suspension does not block user",
                "FAIL",
                f"GET /Tickets/Create -> {after_login.status} {after_login.header('location')}",
            )

        photo_url = main_session.get("/Tickets/Photo/1", follow=False)
        if photo_url.status == 404:
            add("L5 old photo URL is gone", "PASS", "GET /Tickets/Photo/1 -> 404")
        else:
            add("L5 old photo URL is gone", "FAIL", f"GET /Tickets/Photo/1 -> {photo_url.status}")

        sqlite_execute(main_db, "UPDATE AspNetUsers SET LockoutEnd=? WHERE Id=?", (utc_text(-60), student["Id"]))
        policy_check = main_session.get("/Tickets/Create", follow=False)
        if policy_check.status == 200 and "/Identity/Account/Suspended" not in policy_check.url:
            add("M4 expired LockoutEnd policy", "PASS", "authenticated request still allowed with expired LockoutEnd")
        else:
            add(
                "M4 expired LockoutEnd policy",
                "FAIL",
                f"authenticated request -> {policy_check.status} {policy_check.header('location')}",
            )

        ticket_count_before = sqlite_query(
            main_db, "SELECT COUNT(*) AS n FROM Tickets WHERE ReporterId=?", (student["Id"],)
        )[0]["n"]

        photo_table_present = table_exists(main_db, "TicketPhotos")
        photo_rows_before = (
            sqlite_query(main_db, "SELECT COUNT(*) AS n FROM TicketPhotos")[0]["n"]
            if photo_table_present
            else 0
        )
        token = get_token(main_session, "/Tickets/Create")
        multipart_response = main_session.post_multipart(
            "/Tickets/Create",
            ticket_form(room_a, room_b["equipment_id"], uuid.uuid4().hex, token),
            [("Photos", "ignored.jpg", b"\xff\xd8\xff\xe0\x00\x10JFIF", "image/jpeg")],
            follow=False,
        )
        photo_rows_after = (
            sqlite_query(main_db, "SELECT COUNT(*) AS n FROM TicketPhotos")[0]["n"]
            if photo_table_present
            else 0
        )
        file_rejected = (
            multipart_response.status == 200
            and "Select equipment that belongs to the selected room." in multipart_response.text
        )
        if file_rejected and photo_rows_after == photo_rows_before:
            add(
                "L1 file field is ignored and rejected",
                "PASS",
                f"multipart POST -> {multipart_response.status}; photo rows unchanged ({photo_rows_before})",
            )
        else:
            add(
                "L1 file field is ignored and rejected",
                "FAIL",
                f"multipart POST -> {multipart_response.status}; photo rows {photo_rows_before}->{photo_rows_after}",
            )

        invalid_cases = [
            (
                "L1 equipment from another room",
                room_a,
                room_b["equipment_id"],
                "Select equipment that belongs to the selected room.",
            ),
            (
                "L1 inactive room",
                room_inactive,
                room_inactive["equipment_id"],
                "Select an active room.",
            ),
            (
                "L1 missing room id",
                {**room_a, "room_id": 999999},
                999999,
                "Select an active room.",
            ),
        ]
        for name, location, equipment_id, expected in invalid_cases:
            token = get_token(main_session, "/Tickets/Create")
            response = main_session.post_form(
                "/Tickets/Create",
                ticket_form(location, equipment_id, uuid.uuid4().hex, token),
                follow=False,
            )
            rejected = response.status == 200 and expected in response.text
            add(name, "PASS" if rejected else "FAIL", f"status={response.status}; expected message present={expected in response.text}")

        other_invalid_cases = [
            (
                "L1 empty Other equipment name",
                room_a,
                0,
                "",
                "Enter an Other equipment name of 3 to 60 characters using letters, numbers, spaces, and common punctuation.",
            ),
            (
                "L1 script in Other equipment name",
                room_a,
                0,
                "<script>alert(1)</script>",
                "Enter an Other equipment name of 3 to 60 characters using letters, numbers, spaces, and common punctuation.",
            ),
            (
                "L1 Other equipment plus real ID",
                room_a,
                room_a["equipment_id"],
                "Smoke Other",
                "Choose either a listed equipment item or Other (specify), not both.",
            ),
            (
                "L1 Other equipment matches existing item",
                room_a,
                0,
                room_a["equipment_name"],
                "already exists in the room. Select it from the list instead.",
            ),
        ]
        for name, location, equipment_id, other_name, expected in other_invalid_cases:
            token = get_token(main_session, "/Tickets/Create")
            response = main_session.post_form(
                "/Tickets/Create",
                ticket_form(
                    location,
                    equipment_id,
                    uuid.uuid4().hex,
                    token,
                    is_other=True,
                    other_name=other_name,
                ),
                follow=False,
            )
            rejected = response.status == 200 and expected in response.text
            add(
                name,
                "PASS" if rejected else "FAIL",
                f"status={response.status}; expected message present={expected in response.text}",
            )

        ticket_count_after_invalid = sqlite_query(
            main_db, "SELECT COUNT(*) AS n FROM Tickets WHERE ReporterId=?", (student["Id"],)
        )[0]["n"]
        if ticket_count_after_invalid == ticket_count_before:
            add("L1 invalid tickets not persisted", "PASS", "ticket count unchanged after rejected submissions")
        else:
            add("L1 invalid tickets not persisted", "FAIL", "ticket count changed after rejected submissions")

        created_statuses: list[int] = []
        for _ in range(3):
            token = get_token(main_session, "/Tickets/Create")
            response = main_session.post_form(
                "/Tickets/Create",
                ticket_form(room_a, room_a["equipment_id"], uuid.uuid4().hex, token),
                follow=False,
            )
            created_statuses.append(response.status)

        tickets = sqlite_query(
            main_db,
            "SELECT Id, Priority, TrackingNumber FROM Tickets WHERE ReporterId=? AND RoomId=? AND EquipmentId=? ORDER BY Id DESC LIMIT 3",
            (student["Id"], room_a["room_id"], room_a["equipment_id"]),
        )
        if len(tickets) == 3 and created_statuses == [302, 302, 302]:
            add("L5 valid ticket creation", "PASS", f"3 tickets created; statuses={created_statuses}")
        else:
            add("L5 valid ticket creation", "FAIL", f"tickets={len(tickets)} statuses={created_statuses}")

        ticket_ids = tuple(ticket["Id"] for ticket in tickets)
        automatic_logs = sqlite_query(
            main_db,
            f"SELECT Id, Details FROM AuditLogs WHERE Action='ChangePriority' AND AdminId IS NULL AND TicketId IN ({','.join('?' for _ in ticket_ids)}) AND Details LIKE '%(rule)%'",
            ticket_ids,
        ) if ticket_ids else []
        if len(automatic_logs) == 3:
            add("L5 automatic priority audit", "PASS", f"3 automatic ChangePriority audit rows; details contain (rule)")
        else:
            add("L5 automatic priority audit", "FAIL", f"expected 3 automatic audit rows, found {len(automatic_logs)}")

        high_reason = "Smoke high urgency reason for review."
        second_session = Session("127.0.0.1", main_port)
        login(second_session, second_reporter["Email"], STUDENT_PASSWORD)
        token = get_token(second_session, "/Tickets/Create")
        high_response = second_session.post_form(
            "/Tickets/Create",
            ticket_form(
                room_b,
                room_b["equipment_id"],
                uuid.uuid4().hex,
                token,
                urgency="High",
                urgency_reason=f"  {high_reason}  ",
            ),
            follow=False,
        )
        high_ticket = sqlite_query(
            main_db,
            "SELECT Id, Priority, SuggestedPriority, SuggestedPriorityReason, NeedsReview, TrackingNumber "
            "FROM Tickets WHERE ReporterId=? AND RoomId=? AND EquipmentId=? ORDER BY Id DESC LIMIT 1",
            (second_reporter["Id"], room_b["room_id"], room_b["equipment_id"]),
        )
        high_ticket = high_ticket[0] if high_ticket else None
        if (
            high_response.status == 302
            and high_ticket
            and high_ticket["Priority"] == 2
            and high_ticket["SuggestedPriority"] == 2
            and high_ticket["SuggestedPriorityReason"] == high_reason
            and int(high_ticket["NeedsReview"]) == 1
        ):
            add("L5 high urgency needs review", "PASS", "High ticket stored with trimmed reason and NeedsReview=true")
        else:
            add(
                "L5 high urgency needs review",
                "FAIL",
                f"status={high_response.status}; ticket={high_ticket}",
            )

        if high_ticket:
            reporter_detail = second_session.get(f"/Tickets/Details/{high_ticket['Id']}", follow=False)
            if reporter_detail.status == 200 and "Suggested urgency" not in reporter_detail.text and high_reason not in reporter_detail.text:
                add("L5 reporter cannot see urgency reason", "PASS", "reporter details hide suggested urgency and reason")
            else:
                add(
                    "L5 reporter cannot see urgency reason",
                    "FAIL",
                    f"status={reporter_detail.status}; suggested={('Suggested urgency' in reporter_detail.text)}; reason={high_reason in reporter_detail.text}",
                )

        count_before_urgency_validation = sqlite_query(
            main_db, "SELECT COUNT(*) AS n FROM Tickets WHERE ReporterId=?", (student["Id"],)
        )[0]["n"]
        invalid_urgency_cases = [
            ("L5 high urgency short reason rejected", "High", "short", "High urgency requires a reason"),
            ("L5 high urgency markup reason rejected", "High", "<b>unsafe</b> urgency reason", "High urgency requires a reason"),
            ("L5 Critical urgency rejected", "Critical", "", "Urgency must be Low, Medium, or High."),
            ("L5 numeric urgency rejected", "1", "", "Urgency must be Low, Medium, or High."),
        ]
        for name, urgency, reason, expected in invalid_urgency_cases:
            token = get_token(main_session, "/Tickets/Create")
            response = main_session.post_form(
                "/Tickets/Create",
                ticket_form(
                    room_a,
                    room_a["equipment_id"],
                    uuid.uuid4().hex,
                    token,
                    urgency=urgency,
                    urgency_reason=reason,
                ),
                follow=False,
            )
            rejected = response.status == 200 and expected in response.text
            add(name, "PASS" if rejected else "FAIL", f"status={response.status}; expected message present={expected in response.text}")

        count_after_urgency_validation = sqlite_query(
            main_db, "SELECT COUNT(*) AS n FROM Tickets WHERE ReporterId=?", (student["Id"],)
        )[0]["n"]
        if count_after_urgency_validation == count_before_urgency_validation:
            add("L5 invalid urgency not persisted", "PASS", "ticket count unchanged after rejected urgency")
        else:
            add("L5 invalid urgency not persisted", "FAIL", "ticket count changed after rejected urgency")

        token = get_token(second_session, "/Tickets/Create")
        low_reason_response = second_session.post_form(
            "/Tickets/Create",
            ticket_form(
                room_b,
                room_b["equipment_id"],
                uuid.uuid4().hex,
                token,
                urgency="Low",
                urgency_reason="This reason should be ignored for Low urgency.",
            ),
            follow=False,
        )
        low_reason_ticket = sqlite_query(
            main_db,
            "SELECT Id, SuggestedPriority, SuggestedPriorityReason FROM Tickets "
            "WHERE ReporterId=? AND RoomId=? AND EquipmentId=? ORDER BY Id DESC LIMIT 1",
            (second_reporter["Id"], room_b["room_id"], room_b["equipment_id"]),
        )
        low_reason_ticket = low_reason_ticket[0] if low_reason_ticket else None
        if (
            low_reason_response.status == 302
            and low_reason_ticket
            and low_reason_ticket["SuggestedPriority"] == 0
            and low_reason_ticket["SuggestedPriorityReason"] is None
        ):
            add("L5 Low urgency ignores reason", "PASS", "Low ticket stored with no reason")
        else:
            add(
                "L5 Low urgency ignores reason",
                "FAIL",
                f"status={low_reason_response.status}; ticket={low_reason_ticket}",
            )

        heat_student = main_session.get("/Admin/HeatMap", follow=False)
        heat_student_counts = main_session.get("/Admin/HeatMapCounts?floorId=1", follow=False)
        if heat_student.status == 404 and heat_student_counts.status == 404:
            add("A1 heat map removed for student", "PASS", "both old heat map URLs -> 404")
        else:
            add(
                "A1 heat map removed for student",
                "FAIL",
                f"HeatMap={heat_student.status}; HeatMapCounts={heat_student_counts.status}",
            )

        login(main_session, ADMIN_EMAIL, ADMIN_PASSWORD)
        admin_page = main_session.get("/Admin/Users", follow=False)
        if admin_page.status == 200:
            add("Admin login/access", "PASS", "GET /Admin/Users -> 200")
        else:
            add("Admin login/access", "FAIL", f"GET /Admin/Users -> {admin_page.status}")

        heat_admin = main_session.get("/Admin/HeatMap", follow=False)
        heat_admin_counts = main_session.get("/Admin/HeatMapCounts?floorId=1", follow=False)
        if (
            heat_admin.status == 404
            and heat_admin_counts.status == 404
            and "Heat Map" not in admin_page.text
            and "/Admin/HeatMap" not in admin_page.text
        ):
            add("A1 heat map removed for admin", "PASS", "URLs -> 404; menu link absent")
        else:
            add(
                "A1 heat map removed for admin",
                "FAIL",
                f"HeatMap={heat_admin.status}; HeatMapCounts={heat_admin_counts.status}; "
                f"menu_has_heat_map={'Heat Map' in admin_page.text}",
            )

        report_map = main_session.get("/Tickets/Map", follow=False)
        most_reported = main_session.get("/Admin/MostReported", follow=False)
        room_history = main_session.get(f"/Admin/RoomHistory/{room_b['room_id']}", follow=False)
        if report_map.status == 200 and most_reported.status == 200 and room_history.status == 200:
            add("A1 report map and reports still work", "PASS", "Map, Most Reported, Room History -> 200")
        else:
            add(
                "A1 report map and reports still work",
                "FAIL",
                f"Map={report_map.status}; MostReported={most_reported.status}; "
                f"RoomHistory={room_history.status}",
            )

        admin_token = extract_token(admin_page.text)

        it_users = sqlite_query(
            main_db,
            "SELECT u.Id, u.Email FROM AspNetUsers u "
            "JOIN AspNetUserRoles ur ON ur.UserId=u.Id "
            "JOIN AspNetRoles r ON r.Id=ur.RoleId "
            "WHERE r.Name='ITPersonnel' ORDER BY u.Email LIMIT 1",
        )
        if not it_users:
            add("A1 automatic assignment", "FAIL", "no ITPersonnel account exists in the source database")
        else:
            it_user = it_users[0]
            prepare_user(main_db, it_user["Id"], STUDENT_PASSWORD, "ITPersonnel")
            sqlite_execute(
                main_db,
                "UPDATE AspNetUsers SET Availability=0, MaxOpenTickets=5, IsDeactivated=0, LockoutEnd=NULL WHERE Id=?",
                (it_user["Id"],),
            )

            change_response = main_session.post_form(
                "/Admin/ChangeAvailability",
                {
                    "userId": it_user["Id"],
                    "availability": "Available",
                    "maxOpenTickets": "4",
                    "__RequestVerificationToken": admin_token,
                },
                follow=False,
            )
            changed_rows = sqlite_query(
                main_db,
                "SELECT Availability, MaxOpenTickets FROM AspNetUsers WHERE Id=?",
                (it_user["Id"],),
            )
            change_audit = sqlite_query(
                main_db,
                "SELECT Id FROM AuditLogs WHERE Action='AvailabilityChange' AND TargetUserId=? ORDER BY Id DESC LIMIT 1",
                (it_user["Id"],),
            )
            if (
                change_response.status == 302
                and changed_rows
                and changed_rows[0]["Availability"] == 1
                and changed_rows[0]["MaxOpenTickets"] == 4
                and change_audit
            ):
                add("A1 admin changes personnel availability", "PASS", "availability=Available; max=4; audit row found")
            else:
                add(
                    "A1 admin changes personnel availability",
                    "FAIL",
                    f"status={change_response.status}; rows={changed_rows}; audit_rows={len(change_audit)}",
                )

            sqlite_execute(
                main_db,
                "UPDATE AspNetUsers SET Availability=0 WHERE Id<>? AND Id IN ("
                "SELECT u.Id FROM AspNetUsers u "
                "JOIN AspNetUserRoles ur ON ur.UserId=u.Id "
                "JOIN AspNetRoles r ON r.Id=ur.RoleId WHERE r.Name='ITPersonnel')",
                (it_user["Id"],),
            )

            token = get_token(second_session, "/Tickets/Create")
            auto_response = second_session.post_form(
                "/Tickets/Create",
                ticket_form(
                    room_a,
                    room_a["equipment_id"],
                    uuid.uuid4().hex,
                    token,
                    category="Hardware",
                ),
                follow=False,
            )
            auto_ticket_rows = sqlite_query(
                main_db,
                "SELECT Id, TrackingNumber, AssigneeId, Status, NeedsAssignment FROM Tickets "
                "WHERE ReporterId=? AND RoomId=? AND EquipmentId=? AND Category=0 ORDER BY Id DESC LIMIT 1",
                (second_reporter["Id"], room_a["room_id"], room_a["equipment_id"]),
            )
            auto_ticket = auto_ticket_rows[0] if auto_ticket_rows else None
            if (
                auto_response.status == 302
                and auto_ticket
                and auto_ticket["AssigneeId"] == it_user["Id"]
                and auto_ticket["Status"] == 1
                and int(auto_ticket["NeedsAssignment"]) == 0
            ):
                add(
                    "A1 automatic assignment picks available personnel",
                    "PASS",
                    f"ticket {auto_ticket['TrackingNumber']} assigned to {mask_email(it_user['Email'])}",
                )
            else:
                add(
                    "A1 automatic assignment picks available personnel",
                    "FAIL",
                    f"status={auto_response.status}; ticket={auto_ticket}",
                )

            student_availability = second_session.post_form(
                "/Availability/Update",
                {
                    "availability": "Busy",
                    "__RequestVerificationToken": get_token(second_session, "/Tickets/Create"),
                },
                follow=False,
            )
            if student_availability.status in (302, 403):
                add("A1 non-personnel cannot change availability", "PASS", f"status={student_availability.status}")
            else:
                add(
                    "A1 non-personnel cannot change availability",
                    "FAIL",
                    f"status={student_availability.status}",
                )

            personnel_session = Session("127.0.0.1", main_port)
            login(personnel_session, it_user["Email"], STUDENT_PASSWORD)
            availability_page = personnel_session.get("/Availability/Index", follow=False)
            if availability_page.status == 200 and "My Availability" in availability_page.text:
                add("A1 personnel availability page", "PASS", "GET /Availability/Index -> 200")
            else:
                add("A1 personnel availability page", "FAIL", f"GET /Availability/Index -> {availability_page.status}")

            self_change = personnel_session.post_form(
                "/Availability/Update",
                {
                    "availability": "Busy",
                    "__RequestVerificationToken": extract_token(availability_page.text),
                },
                follow=False,
            )
            self_rows = sqlite_query(
                main_db,
                "SELECT Availability FROM AspNetUsers WHERE Id=?",
                (it_user["Id"],),
            )
            self_audit = sqlite_query(
                main_db,
                "SELECT Id FROM AuditLogs WHERE Action='AvailabilityChange' AND TargetUserId=? ORDER BY Id DESC LIMIT 1",
                (it_user["Id"],),
            )
            if self_change.status == 302 and self_rows and self_rows[0]["Availability"] == 2 and self_audit:
                add("A1 personnel update own availability", "PASS", "availability=Busy; audit row found")
            else:
                add(
                    "A1 personnel update own availability",
                    "FAIL",
                    f"status={self_change.status}; rows={self_rows}; audit_rows={len(self_audit)}",
                )

            if auto_ticket:
                still_assigned = sqlite_query(
                    main_db,
                    "SELECT AssigneeId, Status FROM Tickets WHERE Id=?",
                    (auto_ticket["Id"],),
                )[0]
                if still_assigned["AssigneeId"] == it_user["Id"] and still_assigned["Status"] == 1:
                    add("A1 OffDuty or Busy does not move tickets", "PASS", "existing assignment unchanged")
                else:
                    add(
                        "A1 OffDuty or Busy does not move tickets",
                        "FAIL",
                        f"ticket now {dict(still_assigned)}",
                    )

            third_session = Session("127.0.0.1", main_port)
            login(third_session, third_reporter["Email"], STUDENT_PASSWORD)
            token = get_token(third_session, "/Tickets/Create")
            waiting_response = third_session.post_form(
                "/Tickets/Create",
                ticket_form(
                    room_a,
                    room_a["equipment_id"],
                    uuid.uuid4().hex,
                    token,
                    category="Hardware",
                ),
                follow=False,
            )
            waiting_rows = sqlite_query(
                main_db,
                "SELECT Id, TrackingNumber, AssigneeId, Status, NeedsAssignment FROM Tickets "
                "WHERE ReporterId=? AND RoomId=? AND EquipmentId=? AND Category=0 ORDER BY Id DESC LIMIT 1",
                (third_reporter["Id"], room_a["room_id"], room_a["equipment_id"]),
            )
            waiting_ticket = waiting_rows[0] if waiting_rows else None
            if (
                waiting_response.status == 302
                and waiting_ticket
                and waiting_ticket["AssigneeId"] is None
                and int(waiting_ticket["NeedsAssignment"]) == 1
            ):
                add("A1 no candidate flags ticket", "PASS", f"ticket {waiting_ticket['TrackingNumber']} flagged")
            else:
                add(
                    "A1 no candidate flags ticket",
                    "FAIL",
                    f"status={waiting_response.status}; ticket={waiting_ticket}",
                )

            if waiting_ticket:
                assignment_filter = main_session.get("/Admin/Tickets?needsAssignment=true", follow=False)
                if (
                    assignment_filter.status == 200
                    and waiting_ticket["TrackingNumber"] in assignment_filter.text
                    and "needs assignment" in assignment_filter.text
                ):
                    add("A1 needs-assignment filter and badge", "PASS", "flagged ticket and badge visible")
                else:
                    add(
                        "A1 needs-assignment filter and badge",
                        "FAIL",
                        f"status={assignment_filter.status}; tracking={'tracking' if waiting_ticket['TrackingNumber'] in assignment_filter.text else 'missing'}; badge={'needs assignment' in assignment_filter.text}",
                    )

                all_tickets = main_session.get("/Admin/Tickets", follow=False)
                load_visible = bool(re.search(r"Busy\s*(?:,|·)\s*\d+/4", all_tickets.text))
                if (
                    all_tickets.status == 200
                    and it_user["Email"] in all_tickets.text
                    and load_visible
                ):
                    add("A1 admin shows assignee availability and load", "PASS", "email, Busy, and open/max visible")
                else:
                    add(
                        "A1 admin shows assignee availability and load",
                        "FAIL",
                        f"status={all_tickets.status}; email={it_user['Email'] in all_tickets.text}; load={load_visible}",
                    )

                override_required = main_session.post_form(
                    "/Admin/AssignTicket",
                    {
                        "id": str(waiting_ticket["Id"]),
                        "assigneeId": it_user["Id"],
                        "__RequestVerificationToken": admin_token,
                    },
                    follow=True,
                )
                waiting_after_reject = sqlite_query(
                    main_db,
                    "SELECT AssigneeId FROM Tickets WHERE Id=?",
                    (waiting_ticket["Id"],),
                )[0]["AssigneeId"]
                if "needs confirmation" in override_required.text.lower() and waiting_after_reject is None:
                    add("A1 manual override requires confirmation", "PASS", "Busy assignment rejected without confirmation")
                else:
                    add(
                        "A1 manual override requires confirmation",
                        "FAIL",
                        f"status={override_required.status}; message={'needs confirmation' in override_required.text.lower()}; assignee={waiting_after_reject}",
                    )

                override_response = main_session.post_form(
                    "/Admin/AssignTicket",
                    {
                        "id": str(waiting_ticket["Id"]),
                        "assigneeId": it_user["Id"],
                        "confirmOverride": "true",
                        "__RequestVerificationToken": admin_token,
                    },
                    follow=False,
                )
                override_row = sqlite_query(
                    main_db,
                    "SELECT AssigneeId, NeedsAssignment FROM Tickets WHERE Id=?",
                    (waiting_ticket["Id"],),
                )[0]
                override_audit = sqlite_query(
                    main_db,
                    "SELECT Id, Details FROM AuditLogs WHERE Action='Assign' AND TicketId=? AND Details LIKE '%Confirmed manual override%' ORDER BY Id DESC LIMIT 1",
                    (waiting_ticket["Id"],),
                )
                if (
                    override_response.status == 302
                    and override_row["AssigneeId"] == it_user["Id"]
                    and int(override_row["NeedsAssignment"]) == 0
                    and override_audit
                ):
                    add("A1 manual override assigns and audits", "PASS", "override accepted; audit row found")
                else:
                    add(
                        "A1 manual override assigns and audits",
                        "FAIL",
                        f"status={override_response.status}; row={dict(override_row)}; audit_rows={len(override_audit)}",
                    )

        if high_ticket:
            review_page = main_session.get("/Admin/Tickets?needsReview=true", follow=False)
            if (
                review_page.status == 200
                and high_ticket["TrackingNumber"] in review_page.text
                and "needs review" in review_page.text
            ):
                add("L5 admin needs-review filter and badge", "PASS", "needs-review filter shows badge and ticket")
            else:
                add(
                    "L5 admin needs-review filter and badge",
                    "FAIL",
                    f"status={review_page.status}; tracking={high_ticket['TrackingNumber'] in review_page.text}; badge={'needs review' in review_page.text}",
                )

            admin_detail = main_session.get(f"/Tickets/Details/{high_ticket['Id']}", follow=False)
            if (
                admin_detail.status == 200
                and "Suggested urgency" in admin_detail.text
                and high_reason in admin_detail.text
            ):
                add("L5 admin sees suggested urgency", "PASS", "admin details show suggested urgency and reason")
            else:
                add(
                    "L5 admin sees suggested urgency",
                    "FAIL",
                    f"status={admin_detail.status}; suggested={'Suggested urgency' in admin_detail.text}; reason={high_reason in admin_detail.text}",
                )

            review_response = main_session.post_form(
                "/Admin/ChangePriority",
                {
                    "id": str(high_ticket["Id"]),
                    "priority": "High",
                    "__RequestVerificationToken": admin_token,
                },
                follow=False,
            )
            review_row = sqlite_query(
                main_db,
                "SELECT Priority, PriorityIsManual, NeedsReview FROM Tickets WHERE Id=?",
                (high_ticket["Id"],),
            )[0]
            review_logs = sqlite_query(
                main_db,
                "SELECT Id, Details FROM AuditLogs WHERE Action='ReviewPriority' AND AdminId=? AND TicketId=? ORDER BY Id DESC LIMIT 1",
                (admin["Id"], high_ticket["Id"]),
            )
            if (
                review_response.status == 302
                and review_row["Priority"] == 2
                and int(review_row["PriorityIsManual"]) == 1
                and int(review_row["NeedsReview"]) == 0
                and review_logs
            ):
                add("L5 review confirms priority and clears flag", "PASS", "status=302; ReviewPriority audit; flag cleared")
            else:
                add(
                    "L5 review confirms priority and clears flag",
                    "FAIL",
                    f"status={review_response.status}; row={dict(review_row)}; audit_rows={len(review_logs)}",
                )

            cleared_page = main_session.get("/Admin/Tickets?needsReview=true", follow=False)
            if cleared_page.status == 200 and high_ticket["TrackingNumber"] not in cleared_page.text:
                add("L5 reviewed ticket leaves needs-review filter", "PASS", "ticket absent after review")
            else:
                add(
                    "L5 reviewed ticket leaves needs-review filter",
                    "FAIL",
                    f"status={cleared_page.status}; tracking still present={high_ticket['TrackingNumber'] in cleared_page.text}",
                )

        invalid_role = main_session.post_form(
            "/Admin/ChangeRole",
            {
                "userId": student["Id"],
                "role": "SuperAdmin",
                "__RequestVerificationToken": admin_token,
            },
            follow=False,
        )
        invalid_role_logs = sqlite_query(
            main_db,
            "SELECT Id, Reason FROM AuditLogs WHERE Action='ChangeRoleBlocked' AND TargetUserId=? AND Reason LIKE '%invalid role%' ORDER BY Id DESC LIMIT 1",
            (student["Id"],),
        )
        if invalid_role.status == 400 and invalid_role_logs:
            add("M5 invalid role blocked and audited", "PASS", "status=400; ChangeRoleBlocked audit row found")
        else:
            add("M5 invalid role blocked and audited", "FAIL", f"status={invalid_role.status}; audit_rows={len(invalid_role_logs)}")

        missing_user_id = "smoke-missing-" + uuid.uuid4().hex
        missing_user = main_session.post_form(
            "/Admin/ChangeRole",
            {
                "userId": missing_user_id,
                "role": "Student",
                "__RequestVerificationToken": admin_token,
            },
            follow=False,
        )
        missing_user_logs = sqlite_query(
            main_db,
            "SELECT Id, Reason FROM AuditLogs WHERE Action='ChangeRoleBlocked' AND TargetUserId=? AND Reason LIKE '%missing user%' ORDER BY Id DESC LIMIT 1",
            (missing_user_id,),
        )
        if missing_user.status == 404 and missing_user_logs:
            add("M5 missing user blocked and audited", "PASS", "status=404; ChangeRoleBlocked audit row found")
        else:
            add("M5 missing user blocked and audited", "FAIL", f"status={missing_user.status}; audit_rows={len(missing_user_logs)}")

        manual_ticket = tickets[0] if tickets else None
        if manual_ticket:
            manual_response = main_session.post_form(
                "/Admin/ChangePriority",
                {
                    "id": str(manual_ticket["Id"]),
                    "priority": "High",
                    "__RequestVerificationToken": admin_token,
                },
                follow=False,
            )
            manual_logs = sqlite_query(
                main_db,
                "SELECT Id, Details FROM AuditLogs WHERE Action='ChangePriority' AND AdminId=? AND TicketId=? AND Details LIKE '%(manual by%' ORDER BY Id DESC LIMIT 1",
                (admin["Id"], manual_ticket["Id"]),
            )
            if manual_response.status == 302 and manual_logs:
                add("L5 manual priority audit", "PASS", "status=302; manual ChangePriority audit row found")
            else:
                add("L5 manual priority audit", "FAIL", f"status={manual_response.status}; audit_rows={len(manual_logs)}")
        else:
            add("L5 manual priority audit", "FAIL", "no ticket available for manual priority check")

        registration_session = Session("127.0.0.1", main_port)
        known_registration = [measure_registration(registration_session, STUDENT_EMAIL) for _ in range(5)]
        unknown_registration = [measure_registration(registration_session, UNKNOWN_EMAIL) for _ in range(5)]
        known_reg_summary = summarize_registration(known_registration, STUDENT_EMAIL)
        unknown_reg_summary = summarize_registration(unknown_registration, UNKNOWN_EMAIL)
        ok, evidence = compare_measurements(known_reg_summary, unknown_reg_summary, "registration")
        if not (known_reg_summary["message_present"] and unknown_reg_summary["message_present"]):
            ok = False
            evidence += "; generic message missing"
        add(
            "M1 registration known vs unknown",
            "PASS" if ok else "FAIL",
            evidence,
            {"known": known_reg_summary, "unknown": unknown_reg_summary},
        )

        forgot_session = Session("127.0.0.1", main_port)
        known_forgot = [measure_forgot(forgot_session, STUDENT_EMAIL) for _ in range(5)]
        unknown_forgot = [measure_forgot(forgot_session, UNKNOWN_EMAIL) for _ in range(5)]
        known_forgot_summary = summarize_forgot(known_forgot, STUDENT_EMAIL)
        unknown_forgot_summary = summarize_forgot(unknown_forgot, UNKNOWN_EMAIL)
        ok, evidence = compare_measurements(known_forgot_summary, unknown_forgot_summary, "password reset")
        if known_forgot_summary["statuses"] != [302] or unknown_forgot_summary["statuses"] != [302]:
            ok = False
            evidence += "; expected 302 redirect"
        add(
            "M1 password reset known vs unknown",
            "PASS" if ok else "FAIL",
            evidence,
            {"known": known_forgot_summary, "unknown": unknown_forgot_summary},
        )

        stop_app(main_process, main_log_file)
        main_process = None
        main_log_file = None

        listener = CountingSmtpListener()
        smtp_process, smtp_log_file = start_app(smtp_db, smtp_work, smtp_log, smtp_port, "Smtp", listener.port)
        smtp_session = Session("127.0.0.1", smtp_port)
        wait_for_http(smtp_session)
        smtp_token = get_token(smtp_session, "/Identity/Account/ForgotPassword")
        smtp_response = smtp_session.post_form(
            "/Identity/Account/ForgotPassword",
            {"Input.Email": STUDENT_EMAIL, "__RequestVerificationToken": smtp_token},
            follow=False,
        )

        deadline = time.time() + 20
        while time.time() < deadline:
            if listener.count >= 3 and "Email send failed after 3 attempts" in read_log(smtp_log):
                break
            time.sleep(0.25)

        time.sleep(0.5)
        smtp_log_text = read_log(smtp_log)
        smtp_error_lines = [
            line for line in smtp_log_text.splitlines() if "Email send failed after 3 attempts" in line
        ]
        smtp_ok = (
            smtp_response.status == 302
            and listener.count == 3
            and len(smtp_error_lines) == 1
            and mask_email(STUDENT_EMAIL) in smtp_error_lines[0]
            and STUDENT_EMAIL not in smtp_error_lines[0]
        )
        add(
            "M3 broken SMTP retry and masking",
            "PASS" if smtp_ok else "FAIL",
            f"forgot status={smtp_response.status}; smtp connections={listener.count}; error_log_lines={len(smtp_error_lines)}",
            {"smtp_error_line": smtp_error_lines[0] if smtp_error_lines else None},
        )

        stop_app(smtp_process, smtp_log_file)
        smtp_process = None
        smtp_log_file = None
        listener.close()
        listener = None

        source_hash_after = sha256_file(source_db)
        if source_hash_before == source_hash_after:
            add("Source app.db unchanged", "PASS", source_hash_after)
        else:
            add("Source app.db unchanged", "FAIL", f"before={source_hash_before} after={source_hash_after}")

    except Exception as exc:  # noqa: BLE001 - report the failure
        add("smoke harness", "FAIL", f"{type(exc).__name__}: {exc}")
    finally:
        if main_process is not None:
            stop_app(main_process, main_log_file)
        if smtp_process is not None:
            stop_app(smtp_process, smtp_log_file)
        if listener is not None:
            listener.close()

    payload = {
        "temp_root": str(temp_root),
        "source_db": str(source_db),
        "source_db_sha256_before": source_hash_before,
        "source_db_sha256_after": sha256_file(source_db) if source_db.exists() else None,
        "results": results,
        "pass": all(result["status"] == "PASS" for result in results),
    }
    print(json.dumps(payload, indent=2))

    if not keep_temp:
        import shutil

        shutil.rmtree(temp_root, ignore_errors=True)
    else:
        print(f"kept temp files: {temp_root}", file=sys.stderr)

    return 0 if payload["pass"] else 1


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except SmokeError as exc:
        print(json.dumps({"pass": False, "error": str(exc)}, indent=2))
        raise SystemExit(1)
