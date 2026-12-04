"""Shared derived fields for the handbook and battle mark catalogues."""
import json


def _horn_values(mark_type, base_attri_value, arg):
    values = base_attri_value if mark_type == 3 else arg
    if isinstance(values, str):
        values = json.loads(values) if values else None
    return values


def horn_count(mark_type, base_attri_value, arg):
    """Mirror CountermarkXMLInfo.getHornNum from the Windows game client."""
    values = _horn_values(mark_type, base_attri_value, arg)
    if values is None:
        return 5
    return sum(int(value) != 0 for value in values)


def stat_entry_count(mark_type, base_attri_value, arg):
    """Only six-dimensional base/ability values establish real stat entries."""
    values = _horn_values(mark_type, base_attri_value, arg)
    if mark_type not in (0, 3) or values is None or len(values) != 6:
        return None
    return sum(int(value) != 0 for value in values)
