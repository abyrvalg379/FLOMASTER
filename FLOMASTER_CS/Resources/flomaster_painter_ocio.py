"""One-shot Legacy project check for the Painter process launched by FLOMASTER."""
import json
import os
import time

from PySide6.QtCore import QTimer, Qt
from PySide6.QtWidgets import QMessageBox
from substance_painter import project, ui
from substance_painter.colormanagement import Color, GenericColorSpace

_request = None
_deadline = 0


def _matches(request):
    return (project.is_open() and project.is_in_edition_state() and not project.is_busy()
            and os.path.samefile(project.file_path(), request["file"])
            and os.path.samefile(os.environ["OCIO"], request["config"]))


def _legacy(space):
    # Painter 12 rejects named spaces specifically in Legacy mode.
    try:
        Color(0.5, 0.2, 0.3, GenericColorSpace.sRGB).convert(space)
    except Exception as exc:
        return "with a legacy color managed project" in str(exc).lower()
    return False


def _check():
    global _request
    request = _request
    if not request or time.monotonic() > _deadline:
        return
    if not project.is_open() or not project.is_in_edition_state() or project.is_busy():
        QTimer.singleShot(500, _check)
        return
    _request = None
    try:
        values = request["values"]
        if not _matches(request) or not _legacy(values[0]):
            return
        from _substance_painter import project as native
        switch = getattr(native, "switch_color_workflow_to_ocio", None)
        if not switch:
            raise RuntimeError("This Painter version does not support the OCIO switch.")
        box = QMessageBox(ui.get_main_window())
        box.setWindowTitle("FLOMASTER | OpenColorIO")
        box.setTextFormat(Qt.TextFormat.PlainText)
        box.setText("Switch this Legacy project to OpenColorIO?")
        box.setInformativeText(
            os.path.basename(request["file"]) + "\n" + request["config"] +
            "\n\nPainter will recompute channels. Colors may change. "
            "FLOMASTER will not save the project.")
        box.setStandardButtons(QMessageBox.StandardButton.Yes | QMessageBox.StandardButton.No)
        box.setDefaultButton(QMessageBox.StandardButton.No)
        if box.exec() != QMessageBox.StandardButton.Yes:
            return
        if not _matches(request) or not _legacy(values[0]):
            return
        # An empty path produces an invalid Custom configuration in Painter 12.
        switch(request["config"], *values)
        if _legacy(values[0]):
            raise RuntimeError("The project is still in Legacy mode.")
    except Exception as exc:
        QMessageBox.warning(ui.get_main_window(), "FLOMASTER | OpenColorIO",
                            "Check Project Configuration before saving.\n" + str(exc))


def start_plugin():
    global _request, _deadline
    raw = os.environ.pop("FLOMASTER_PAINTER_REQUEST", None)
    if raw:
        _request = json.loads(raw)
        _deadline = time.monotonic() + 180
        QTimer.singleShot(500, _check)


def close_plugin():
    global _request
    _request = None
