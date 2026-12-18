import json
import re
from dataclasses import dataclass
from datetime import date
from decimal import Decimal
from enum import StrEnum
from typing import Optional, Self


def _unique(pairs):
    obj = dict(pairs)
    if len(obj) != len(pairs):
        raise ValueError
    return obj


def _object(raw, allowed, required):
    try:
        obj = json.loads(raw, object_pairs_hook=_unique)
    except (ValueError, RecursionError):
        raise ValueError from None
    if type(obj) is not dict or not required <= obj.keys() <= allowed:
        raise ValueError
    return obj


def _text(value):
    if type(value) is not str or not value.strip() or re.search(r"[\ud800-\udfff]", value):
        raise ValueError
    return value


def _integer(value, low, high):
    if type(value) is not int or not low <= value <= high:
        raise ValueError
    return value


def _status(value, enum):
    if type(value) is not str or value not in enum:
        raise ValueError
    return enum(value)


def _day(value):
    if not re.fullmatch(r"[0-9]{4}-[0-9]{2}-[0-9]{2}", _text(value)):
        raise ValueError
    try:
        return date.fromisoformat(value)
    except ValueError:
        raise ValueError from None


def _amount(value):
    if not re.fullmatch(r"-?[0-9]+(\.[0-9]+)?", _text(value)):
        raise ValueError
    whole, _, fraction = value.removeprefix("-").partition(".")
    fraction = fraction.rstrip("0")
    digits = (whole + fraction).lstrip("0")
    if len(fraction) > 28 or (len(digits), digits) > (29, "79228162514264337593543950335"):
        raise ValueError
    return Decimal(value)


def _encode(value, expected):
    if type(value) is not expected:
        raise ValueError
    if expected is Decimal:
        if not value.is_finite():
            raise ValueError
        return format(value, "f")
    if expected is date:
        return value.isoformat()
    return value
