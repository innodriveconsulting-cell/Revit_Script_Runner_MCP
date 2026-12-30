"""Stand-in for RevitServices.Transactions: TransactionManager.Instance."""

from RevitServices import _runner


class _TransactionManagerInstance(object):
    def EnsureInTransaction(self, document):
        """Open a transaction on the document unless one is already open (Dynamo behaviour)."""
        _runner.require().EnsureInTransaction(document)

    def TransactionTaskDone(self):
        """Mark this step done. As in Dynamo, the transaction stays open until closed."""
        _runner.require().TransactionTaskDone()

    def ForceCloseTransaction(self):
        """Commit and close the open transaction, if any."""
        _runner.require().ForceCloseTransaction()


class TransactionManager(object):
    """Dynamo-compatible entry point: TransactionManager.Instance."""

    Instance = _TransactionManagerInstance()
