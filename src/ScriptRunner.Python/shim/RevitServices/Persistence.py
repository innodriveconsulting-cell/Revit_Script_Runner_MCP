"""Stand-in for RevitServices.Persistence: DocumentManager.Instance."""

from RevitServices import _runner


class _DocumentManagerInstance(object):
    @property
    def CurrentDBDocument(self):
        return _runner.require().CurrentDBDocument

    @property
    def CurrentUIDocument(self):
        return _runner.require().CurrentUIDocument

    @property
    def CurrentUIApplication(self):
        return _runner.require().CurrentUIApplication

    def Regenerate(self):
        _runner.require().CurrentDBDocument.Regenerate()


class DocumentManager(object):
    """Dynamo-compatible entry point: DocumentManager.Instance."""

    Instance = _DocumentManagerInstance()
