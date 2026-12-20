# ⏳ DCA001 — Await expression is missing `ConfigureAwait`

Reports `Await` expressions whose awaited value exposes a `ConfigureAwait(Boolean)` method but is not configured.

- **Severity:** Warning
- **Category:** Reliability
- **Code fix:** ✔️ Adds `.ConfigureAwait(True)` (keeps the current behavior for standard tasks) or `.ConfigureAwait(False)`
- **Equivalent to:** Microsoft [CA2007](https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca2007) *"Do not directly await a Task"*
- **Configuration:** `devcase_analyzers.configure_await_named_argument = true` emits the named Boolean argument for either action

---

## 💡 Why

When an asynchronous method awaits a [Task](https://learn.microsoft.com/en-us/dotnet/api/system.threading.tasks.task) directly, continuation usually occurs in the same thread that created the task, depending on the async context. This behavior can be costly in terms of performance and can result in a deadlock on the UI thread. Consider calling [Task.ConfigureAwait(Boolean)](https://learn.microsoft.com/en-us/dotnet/api/system.threading.tasks.task.configureawait#system-threading-tasks-task-configureawait\(system-boolean\)) to signal your intention for continuation.

Calling `ConfigureAwait(True)` explicitly preserves the default behavior for these standard awaitables. This is appropriate when the continuation needs the captured context, such as when updating WinForms or WPF controls, or when the default behavior is intentional. Calling `ConfigureAwait(False)` avoids capturing that context and is often appropriate in reusable library code. It does not guarantee a different thread or prevent every deadlock.

DCA001 remains enabled by default on both .NET Framework and modern .NET because CA2007 is not enabled by default. DCA001 also recognizes custom awaitables exposing `ConfigureAwait(Boolean)` and supports named arguments in its fixes. If CA2007 is enabled separately, disable one of the two rules to avoid duplicate diagnostics.

## 🔎 Detection

The analyzer first applies a fast syntactic check (the awaited expression already ends with `.ConfigureAwait(...)`), then asks the semantic model whether the awaited type, or one of its base types or generic constraints, declares an instance `ConfigureAwait(Boolean)` method. That excludes awaitables that do not expose this method. The code fix also validates that the replacement binds and remains awaitable.

A custom awaitable is not reported inside its own `ConfigureAwait` implementation if appending `ConfigureAwait(True)` or `ConfigureAwait(False)` would call that implementation recursively. A replacement that cannot be validated is not offered.

## ❌ Non-compliant

```vb
Public Async Function RunAsync() As Task
    Await Task.Delay(1000)
    Dim value As Integer = Await GetValueAsync()
    Dim other As Integer = Await New ValueTask(Of Integer)(5)
End Function

Public Async Function ProcessAsync(Of T As Task)(work As T) As Task
    Await work ' T is constrained to Task, so it can be configured.
End Function
```

## ✔️ Compliant / not reported

```vb
Await Task.Delay(1000).ConfigureAwait(False)
Await Task.Delay(1000).ConfigureAwait(True)       ' An explicit decision is respected (UI code, xUnit test methods).
Await Task.Yield()                                 ' YieldAwaitable has no ConfigureAwait.

Dim configured As ConfiguredTaskAwaitable = Task.Delay(1).ConfigureAwait(False)
Await configured                                   ' Already configured.
```

> [!TIP]
> In **xUnit** test methods (`<Fact>`, `<Theory>`), use `ConfigureAwait(True)`: xUnit's own rule **xUnit1030** warns against `ConfigureAwait(False)` there because it can bypass the parallelization limits, and DCA001 accepts the explicit `True`. Helper methods called by the tests should keep `ConfigureAwait(False)`.

## 🔧 Code fix

Two independent actions are offered, in this order, for standard tasks:

1. `Add '.ConfigureAwait(True)' (keeps the current behavior)` — makes the default explicit.
2. `Add '.ConfigureAwait(False)'` — changes the context-capture policy deliberately.

For custom awaitables, the first action is not labeled as behavior-preserving unless the standard task methods are actually used: the semantics of a custom implementation cannot be inferred from its Boolean parameter alone.

Both actions support Fix All in the document, project and solution. The selected Boolean value is used consistently, already configured expressions remain untouched, and nested `Await` expressions are handled in the same pass.

```vb
' Before
Await Task.Delay(1) ' keep this comment
Return Await GetValueAsync() + 1

' After (keeps the current behavior)
Await Task.Delay(1).ConfigureAwait(True) ' keep this comment
Return Await GetValueAsync().ConfigureAwait(True) + 1

' Alternatively, choose False when context capture is unnecessary.
Await Task.Delay(1).ConfigureAwait(False) ' keep this comment
Return Await GetValueAsync().ConfigureAwait(False) + 1
```

Expressions that would change meaning when followed by a member access are parenthesized:

```vb
' Before
Await source?.GetTaskAsync()
Await Await GetNestedAsync()

' After
Await (source?.GetTaskAsync()).ConfigureAwait(False)
Await (Await GetNestedAsync().ConfigureAwait(False)).ConfigureAwait(False)
```

> [!NOTE]
> `Await x?.RunAsync().ConfigureAwait(False)` does not compile in VB.NET (the result is a `Nullable(Of ConfiguredTaskAwaitable)`), which is why the parentheses are required.

## ⚙️ Configuration

```ini
[*.vb]
devcase_analyzers.configure_await_named_argument = true
```

```vb
Await Task.Delay(1).ConfigureAwait(continueOnCapturedContext:=True)
Await Task.Delay(1).ConfigureAwait(continueOnCapturedContext:=False)
```

For custom awaitables, the fix uses the actual parameter name when it binds to the same overload; otherwise it retains a positional argument.

## 🔕 How to disable

Use the narrowest scope that fits, and write down the reason.

**Solution, project or folder**: in the `.editorconfig` file that applies to that scope:

```ini
[*.vb]
dotnet_diagnostic.DCA001.severity = none
```

To keep the rule but change how it is shown, use `suggestion`, `warning` or `error` instead of `none`.

**A few lines of code**: with preprocessor directives:

```vb
#Disable Warning DCA001 ' Reason.
' Code that does not follow the rule.
#Enable Warning DCA001
```

**A type or member**: with an attribute:

```vb
<System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "DCA001:Await expression is missing ConfigureAwait", Justification:="Reason.")>
```

**The whole project, from code**: in a `GlobalSuppressions.vb` file:

```vb
<Assembly: System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "DCA001:Await expression is missing ConfigureAwait", Justification:="Reason.", Scope:="module")>
```
