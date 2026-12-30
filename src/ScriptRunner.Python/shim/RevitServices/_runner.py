"""Holds the Script Runner host for the current run."""

host = None


def bind(new_host):
    """Bind the host for a run, or None after it."""
    global host
    host = new_host


def require():
    """Return the bound host or explain why there is none."""
    if host is None:
        raise RuntimeError(
            "RevitServices (DocumentManager, TransactionManager) is only available when "
            "Script Runner runs the script inside Revit."
        )
    return host
