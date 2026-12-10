# Review correction 01: setup handoff wording

The task spec's ownership section still says the connection task calls "this task's initialization path," but task 1 deliberately adds no runtime initializer. Update that line to state that task 2 owns and calls the single runtime Unity Services initialization path in `SessionSystem`. Link this correction from the main task spec. Verify the spec has no other claim that task 1 wrote runtime code. No package or project configuration change is required.
