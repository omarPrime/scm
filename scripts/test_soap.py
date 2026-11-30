#!/usr/bin/env python3
"""
SOAP Client & Verification Script for Task 3
Author: Omar Youssef (Student ID: 2124007, N=4008)
Zero external dependencies - uses standard library urllib.request.
"""

import sys
import urllib.request
import urllib.error

SOAP_ENDPOINT = "http://localhost:5001/AvailabilityService.svc"
ACTION = "http://scm4008.events/ticketcapacity/AvailabilityService/GetAvailability"

def send_soap(resource_id: str) -> str:
    body = f"""<?xml version="1.0" encoding="utf-8"?>
<soapenv:Envelope xmlns:soapenv="http://schemas.xmlsoap.org/soap/envelope/" xmlns:tem="http://scm4008.events/ticketcapacity">
   <soapenv:Header/>
   <soapenv:Body>
      <tem:GetAvailability>
         <tem:resourceId>{resource_id}</tem:resourceId>
      </tem:GetAvailability>
   </soapenv:Body>
</soapenv:Envelope>"""

    req = urllib.request.Request(
        SOAP_ENDPOINT,
        data=body.encode("utf-8"),
        headers={
            "Content-Type": "text/xml; charset=utf-8",
            "SOAPAction": f'"{ACTION}"'
        },
        method="POST"
    )

    try:
        with urllib.request.urlopen(req, timeout=5) as response:
            return response.status, response.read().decode("utf-8")
    except urllib.error.HTTPError as e:
        return e.code, e.read().decode("utf-8")
    except Exception as e:
        return None, str(e)

def main():
    print("=" * 60)
    print(" SCM-4008 SOAP 1.1 Test Suite")
    print(" Testing endpoint: http://localhost:5001/AvailabilityService.svc")
    print("=" * 60)

    # 1. Valid Request (4008-R1)
    print("\n[TEST 1] Querying valid resource '4008-R1' via SOAP...")
    status, response = send_soap("4008-R1")
    print(f"HTTP Status: {status}")
    print(f"Response XML:\n{response}")

    # 2. Invalid Request (Fault expected)
    print("\n[TEST 2] Querying INVALID resource 'INVALID-999' (SOAP Fault expected)...")
    status, fault_resp = send_soap("INVALID-999")
    print(f"HTTP Status: {status}")
    print(f"Response XML (SOAP Fault):\n{fault_resp}")

    print("\n" + "=" * 60)

if __name__ == "__main__":
    main()
