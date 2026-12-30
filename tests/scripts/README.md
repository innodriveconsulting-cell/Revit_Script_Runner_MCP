# Test scripts

Small scripts sent to `run_script` to check the add-in in a real Revit. They must run
on IronPython 3.4 and CPython 3 and are not type-checked. Run them only on a model copy.

| Script | Mode | Expected |
|---|---|---|
| hello.py | dry_run | status success, OUT and stdout returned, no changes |
| create_one_pipe.py | dry_run, then commit | dry run: 1 Pipes added, model unchanged afterwards; commit: pipe kept |
| raise_error.py | commit | script_error, traceback names line 9, no changes kept |
| modify_parameter.py | dry_run | 1 element modified (IN[0] = element id) |
| delete_element.py | dry_run | element IN[0] deleted, category resolved, element still there afterwards |
| view_with_filter.py | dry_run | a 3D view and a filter added |
| subtransaction.py | dry_run | SubTransaction inside a Transaction works; 1 element modified |
| leave_transaction_open.py | dry_run | script_error, note that the open transaction was rolled back |
| save_inside_run.py | dry_run | records what Revit does when Save is called during a run |
| two_documents.py | dry_run | needs two open project documents; both changes rolled back |
| deep_recursion.py | dry_run | RecursionError with note; Revit stays alive |
| overlapping_pipes.py | dry_run | any overlap warning recorded with element ids; no dialog |
| overlapping_walls.py | dry_run | "walls overlap" warning with both wall ids; no dialog; status success |
| error_failure.py | dry_run | Error recorded, transaction rolled back, status success with partial true (a commit gives revit_error) |
| while_true.py | dry_run, timeout_s 5 | status timeout after about 5 s; Revit responsive |
| memory_hog.py | dry_run, max_memory_mb 256 | stopped by the memory guard; Revit responsive |
| taskdialog.py | dry_run | rejected before running, note names line 3 |
| taskdialog_bypass.py | dry_run | shows whether API task dialogs are intercepted (if one appears, click Close) |
| comment_all_elements.py | dry_run | more than 50 modified: counts complete, lists cut to 50 with details, truncated true, get_run full=true has every id |
| live_collector_delete.py | dry_run | pre-scan warning on line 9 quoting the loop line; status success, nothing changed |
| partial_failure.py | dry_run | status success, partial true, failedTransactions lists "Test failing step"; the pipe from the first step listed as added |
| copy_pipe_type.py | dry_run | the new pipe type counted under changeSummaryByCategory.types, isType true |
| delete_one_pipe.py | dry_run, commit_dry_run | IN[0] = a pipe id; the deleted pipe reported under "Pipes" in both results |
| family_warning.py | dry_run | warning from the family document carries that document's title, not the target's |
