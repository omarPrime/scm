#!/usr/bin/env python3
"""
JWT Token Generator for SCM-4008 Assignment
Author: Omar Youssef (Student ID: 2124007, N=4008)
Zero external dependencies - uses standard library.
"""

import os
import sys
import time
import json
import base64
import hmac
import hashlib

DEFAULT_SECRET = "SCM-4008-Super-Secure-Secret-Key-Must-Be-At-Least-256-Bits-Long-2026!"
ISSUER = "SCM-4008-AuthServer"
AUDIENCE = "SCM-4008-Microservices"

def b64url_encode(data: bytes) -> str:
    return base64.urlsafe_b64encode(data).rstrip(b"=").decode("utf-8")

def create_jwt(username: str, role: str, expiry_minutes: int = 60, secret: str = None) -> str:
    key = (secret or os.getenv("JWT_SECRET_KEY") or DEFAULT_SECRET).encode("utf-8")
    now = int(time.time())
    exp = now + (expiry_minutes * 60)

    header = {
        "alg": "HS256",
        "typ": "JWT"
    }

    payload = {
        "unique_name": username,
        "role": role,
        "sub": username,
        "jti": os.urandom(16).hex(),
        "nbf": now if expiry_minutes >= 0 else now + (expiry_minutes * 60) - 60,
        "exp": exp,
        "iat": now,
        "iss": ISSUER,
        "aud": AUDIENCE
    }

    header_b64 = b64url_encode(json.dumps(header, separators=(",", ":")).encode("utf-8"))
    payload_b64 = b64url_encode(json.dumps(payload, separators=(",", ":")).encode("utf-8"))
    signing_input = f"{header_b64}.{payload_b64}".encode("utf-8")

    signature = hmac.new(key, signing_input, hashlib.sha256).digest()
    signature_b64 = b64url_encode(signature)

    return f"{header_b64}.{payload_b64}.{signature_b64}"

def main():
    print("=" * 60)
    print(" SCM-4008 JWT Token Generator")
    print(" Student: Omar Youssef | ID: 2124007 | Project: Events (N=4008)")
    print("=" * 60)

    user_token = create_jwt("student_user", "User", expiry_minutes=120)
    admin_token = create_jwt("instructor_admin", "Admin", expiry_minutes=120)
    expired_token = create_jwt("expired_user", "User", expiry_minutes=-10)

    print("\n[1] USER Token (Role: User - Can GET/POST, cannot PUT/DELETE):")
    print(user_token)

    print("\n[2] ADMIN Token (Role: Admin - Full access including PUT/DELETE):")
    print(admin_token)

    print("\n[3] EXPIRED Token (For testing 401 Unauthorized rejection):")
    print(expired_token)

    print("\n" + "=" * 60)

if __name__ == "__main__":
    main()
