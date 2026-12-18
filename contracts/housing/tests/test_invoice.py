import json
import sys
import unittest
from dataclasses import FrozenInstanceError, replace
from datetime import date
from decimal import Decimal, localcontext
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "generated/python"))

from housing_contracts.v1 import GetInvoiceRequest, Invoice, InvoiceStatus


def samples(name):
    return (ROOT / "fixtures" / name).read_text(encoding="utf-8").splitlines()


class InvoiceTests(unittest.TestCase):
    def test_round_trip(self):
        for model, name in [(GetInvoiceRequest, "requests"), (Invoice, "invoices")]:
            for raw in samples(name + ".jsonl"):
                with self.subTest(raw=raw), localcontext() as context:
                    context.prec = 3
                    expected = json.loads(raw)
                    value = model.from_json(raw)
                    self.assertEqual(expected, json.loads(value.to_json()))
                    self.assertEqual(value.number, expected["number"])
                    with self.assertRaises(FrozenInstanceError):
                        value.number = "other"
                    if model is Invoice:
                        self.assertIs(value.status, InvoiceStatus(expected["status"]))
                        self.assertIs(type(value.year), int)
                        self.assertIs(type(value.month), int)
                        for key in ("total", "paid", "balance"):
                            self.assertIs(type(getattr(value, key)), Decimal)
                            self.assertEqual(getattr(value, key), Decimal(expected[key]))
                        for key, day in [("issuedOn", value.issued_on), ("dueOn", value.due_on)]:
                            self.assertEqual(day, date.fromisoformat(expected[key]) if key in expected else None)

    def test_rejected_payloads(self):
        for model, name in [(GetInvoiceRequest, "requests"), (Invoice, "invoices")]:
            for raw in samples(f"rejected-{name}.txt"):
                with self.subTest(raw=raw), self.assertRaises(ValueError) as error:
                    model.from_json(raw)
                self.assertEqual(str(error.exception), "")

    def test_writer_rejects_invalid_values(self):
        sample = Invoice.from_json(samples("invoices.jsonl")[0])
        for value in [GetInvoiceRequest(" "), replace(sample, month=True),
                      replace(sample, status="Issued"), replace(sample, total=Decimal("1E-29"))]:
            with self.assertRaises(ValueError):
                value.to_json()

    def test_redundant_fractional_zeros(self):
        raw = samples("invoices.jsonl")[2].replace('335"', '335.00"')
        self.assertEqual(Invoice.from_json(raw).total, Decimal("79228162514264337593543950335"))
