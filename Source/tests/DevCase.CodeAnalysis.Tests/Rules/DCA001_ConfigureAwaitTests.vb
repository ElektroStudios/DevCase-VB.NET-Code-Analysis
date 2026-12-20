#Region " Option Statements "

Option Strict On
Option Explicit On
Option Infer Off

#End Region

#Region " Imports "

Imports System.Collections.Generic
Imports System.Collections.Immutable
Imports System.Threading.Tasks

Imports Microsoft.CodeAnalysis
Imports Microsoft.CodeAnalysis.CodeActions

Imports DevCase.Core.Diagnostics.Dotnet.CodeAnalysis.Analyzers
Imports DevCase.Core.Diagnostics.Dotnet.CodeAnalysis.CodeFixes

Imports Xunit

#End Region

#Region " DCA001_ConfigureAwaitTests "

Namespace DevCase.Core.Diagnostics.Dotnet.CodeAnalysis.Tests

    ''' <summary>
    ''' Tests of rule DCA001 (missing ConfigureAwait) and its code fixes.
    ''' </summary>
    Public NotInheritable Class DCA001_ConfigureAwaitTests

#Region " Fields "

        ''' <summary>
        ''' The analyzer under test.
        ''' </summary>
        Private Shared ReadOnly Analyzer As New ConfigureAwaitAnalyzer()

        ''' <summary>
        ''' The code fix provider under test.
        ''' </summary>
        Private Shared ReadOnly Provider As New ConfigureAwaitCodeFixProvider()

#End Region

#Region " Constructors "

        ''' <summary>
        ''' Initializes a new instance of the <see cref="DCA001_ConfigureAwaitTests"/> class.
        ''' </summary>
        Public Sub New()
        End Sub

#End Region

#Region " Test Methods "

        ''' <summary>
        ''' Verifies that a replacement does not call its own enclosing member, while other callers remain eligible.
        ''' </summary>
        '''
        ''' <param name="includeNamedParameter">
        ''' Whether the named-argument option is enabled.
        ''' </param>
        ''' 
        ''' <returns>
        ''' A <see cref="Task"/> that represents the asynchronous test.
        ''' </returns>
        <Theory>
        <InlineData(False)>
        <InlineData(True)>
        Public Async Function DoesNotReport_ReplacementWouldIntroduceRecursion(includeNamedParameter As Boolean) As Task
            Dim editorConfig As String = $"devcase_analyzers.configure_await_named_argument = {If(includeNamedParameter, "true", "false")}"
            Await AnalyzerTestHost.VerifyAnalyzerAsync(Analyzer, "
Imports System.Runtime.CompilerServices

Public Class C
    Public Function GetAwaiter() As TaskAwaiter(Of Integer)
        Return Task.FromResult(1).GetAwaiter()
    End Function

    Public Async Function ConfigureAwait(capture As Boolean) As Task(Of Integer)
        Return Await Me
    End Function

    Public Async Function Other() As Task(Of Integer)
        Return [|Await Me|]
    End Function
End Class
", editorConfig:=editorConfig).ConfigureAwait(True)
        End Function

        ''' <summary>
        ''' Verifies that rule DCA001 reports awaiting a <see cref="Task"/> or <see cref="ValueTask"/> without <c>ConfigureAwait</c>.
        ''' </summary>
        '''
        ''' <returns>
        ''' A <see cref="Task"/> that represents the asynchronous test.
        ''' </returns>
        <Fact>
        Public Async Function Reports_UnconfiguredAwait_OnTaskAndValueTask() As Task
            Await AnalyzerTestHost.VerifyAnalyzerAsync(Analyzer, "
Imports System.Threading.Tasks
Public Class C
    Public Async Function RunAsync() As Task
        [|Await Task.Delay(1)|]
        Dim value As Integer = [|Await GetValueAsync()|]
        Dim other As Integer = [|Await New ValueTask(Of Integer)(5)|]
    End Function
    Private Function GetValueAsync() As Task(Of Integer)
        Return Task.FromResult(1)
    End Function
End Class
").ConfigureAwait(True)
        End Function

        ''' <summary>
        ''' Verifies that rule DCA001 does not report configured awaitables, or awaitables without <c>ConfigureAwait</c>.
        ''' </summary>
        '''
        ''' <returns>
        ''' A <see cref="Task"/> that represents the asynchronous test.
        ''' </returns>
        <Fact>
        Public Async Function DoesNotReport_ConfiguredOrNonConfigurableAwaitables() As Task
            Await AnalyzerTestHost.VerifyAnalyzerAsync(Analyzer, "
Imports System.Runtime.CompilerServices
Imports System.Threading.Tasks
Public Class C
    Public Async Function RunAsync(source As C) As Task
        Await Task.Delay(1).ConfigureAwait(False)
        Await Task.Delay(1).ConfigureAwait(True)
        Await Task.Delay(1).ConfigureAwait(continueOnCapturedContext:=True)
        Await Task.Delay(1).ConfigureAwait(continueOnCapturedContext:=False)
        Dim capture As Boolean = True
        Await Task.Delay(1).ConfigureAwait(capture)
        Await (Task.Delay(1).ConfigureAwait(False))
        Await Task.Delay(1).configureawait(False)
        Await Task.Yield()
        Dim configured As ConfiguredTaskAwaitable = Task.Delay(1).ConfigureAwait(False)
        Await configured
        Await (source?.GetTaskAsync()).ConfigureAwait(False)
    End Function
    Private Function GetTaskAsync() As Task
        Return Task.CompletedTask
    End Function
End Class
").ConfigureAwait(True)
        End Function

        ''' <summary>
        ''' Verifies that the code fix of rule DCA001 appends the chosen Boolean value.
        ''' </summary>
        '''
        ''' <param name="continueOnCapturedContext">
        ''' The Boolean value selected by the code action.
        ''' </param>
        ''' 
        ''' <returns>
        ''' A <see cref="Task"/> that represents the asynchronous test.
        ''' </returns>
        <Theory>
        <InlineData(True)>
        <InlineData(False)>
        Public Async Function Fix_InjectsConfigureAwait(continueOnCapturedContext As Boolean) As Task
            Dim key As String = If(continueOnCapturedContext, ConfigureAwaitCodeFixProvider.TrueKey, ConfigureAwaitCodeFixProvider.FalseKey)
            Dim value As String = If(continueOnCapturedContext, "True", "False")
            Await AnalyzerTestHost.VerifyCodeFixAsync(Analyzer, Provider, "
Imports System.Threading.Tasks
Public Class C
    Public Async Function RunAsync() As Task(Of Integer)
        [|Await Task.Delay(1)|] ' keep this comment
        Return [|Await GetValueAsync()|] + 1
    End Function
    Private Function GetValueAsync() As Task(Of Integer)
        Return Task.FromResult(1)
    End Function
End Class
", $"
Imports System.Threading.Tasks
Public Class C
    Public Async Function RunAsync() As Task(Of Integer)
        Await Task.Delay(1).ConfigureAwait({value}) ' keep this comment
        Return Await GetValueAsync().ConfigureAwait({value}) + 1
    End Function
    Private Function GetValueAsync() As Task(Of Integer)
        Return Task.FromResult(1)
    End Function
End Class
", equivalenceKey:=key).ConfigureAwait(True)
        End Function

        ''' <summary>
        ''' Verifies that the code fix of rule DCA001 writes a named argument when the option is enabled.
        ''' </summary>
        '''
        ''' <param name="continueOnCapturedContext">
        ''' The Boolean value selected by the code action.
        ''' </param>
        ''' 
        ''' <returns>
        ''' A <see cref="Task"/> that represents the asynchronous test.
        ''' </returns>
        <Theory>
        <InlineData(True)>
        <InlineData(False)>
        Public Async Function Fix_UsesNamedArgument_WhenConfigured(continueOnCapturedContext As Boolean) As Task
            Dim key As String = If(continueOnCapturedContext, ConfigureAwaitCodeFixProvider.TrueKey, ConfigureAwaitCodeFixProvider.FalseKey)
            Dim value As String = If(continueOnCapturedContext, "True", "False")
            Await AnalyzerTestHost.VerifyCodeFixAsync(Analyzer, Provider, "
Imports System.Threading.Tasks
Public Class C
    Public Async Function RunAsync() As Task
        Await Task.Delay(1)
    End Function
End Class
", $"
Imports System.Threading.Tasks
Public Class C
    Public Async Function RunAsync() As Task
        Await Task.Delay(1).ConfigureAwait(continueOnCapturedContext:={value})
    End Function
End Class
", equivalenceKey:=key, editorConfig:="devcase_analyzers.configure_await_named_argument = true").ConfigureAwait(True)
        End Function

        ''' <summary>
        ''' Verifies that the code fix of rule DCA001 parenthesizes null-conditional and nested <c>Await</c> expressions.
        ''' </summary>
        '''
        ''' <param name="continueOnCapturedContext">
        ''' The Boolean value selected by the code action.
        ''' </param>
        ''' 
        ''' <returns>
        ''' A <see cref="Task"/> that represents the asynchronous test.
        ''' </returns>
        <Theory>
        <InlineData(True)>
        <InlineData(False)>
        Public Async Function Fix_ParenthesizesNullConditionalAndNestedAwait(continueOnCapturedContext As Boolean) As Task
            Dim key As String = If(continueOnCapturedContext, ConfigureAwaitCodeFixProvider.TrueKey, ConfigureAwaitCodeFixProvider.FalseKey)
            Dim value As String = If(continueOnCapturedContext, "True", "False")
            Await AnalyzerTestHost.VerifyCodeFixAsync(Analyzer, Provider, "
Imports System.Threading.Tasks
Public Class C
    Public Async Function RunAsync(source As C) As Task
        Await source?.GetTaskAsync()
        Await Await GetNestedAsync()
        Dim task As Task = Task.CompletedTask
        Await If(task, Task.CompletedTask)
    End Function
    Private Function GetTaskAsync() As Task
        Return Task.CompletedTask
    End Function
    Private Function GetNestedAsync() As Task(Of Task)
        Return Task.FromResult(Task.CompletedTask)
    End Function
End Class
", $"
Imports System.Threading.Tasks
Public Class C
    Public Async Function RunAsync(source As C) As Task
        Await (source?.GetTaskAsync()).ConfigureAwait({value})
        Await (Await GetNestedAsync().ConfigureAwait({value})).ConfigureAwait({value})
        Dim task As Task = Task.CompletedTask
        Await If(task, Task.CompletedTask).ConfigureAwait({value})
    End Function
    Private Function GetTaskAsync() As Task
        Return Task.CompletedTask
    End Function
    Private Function GetNestedAsync() As Task(Of Task)
        Return Task.FromResult(Task.CompletedTask)
    End Function
End Class
", equivalenceKey:=key).ConfigureAwait(True)
        End Function

        ''' <summary>
        ''' Verifies that Fix All of rule DCA001 configures every <c>Await</c> of a document.
        ''' </summary>
        '''
        ''' <param name="continueOnCapturedContext">
        ''' The Boolean value selected by the code action.
        ''' </param>
        ''' 
        ''' <returns>
        ''' A <see cref="Task"/> that represents the asynchronous test.
        ''' </returns>
        <Theory>
        <InlineData(True)>
        <InlineData(False)>
        Public Async Function FixAll_FixesEveryAwaitInDocument(continueOnCapturedContext As Boolean) As Task
            Dim key As String = If(continueOnCapturedContext, ConfigureAwaitCodeFixProvider.TrueKey, ConfigureAwaitCodeFixProvider.FalseKey)
            Dim value As String = If(continueOnCapturedContext, "True", "False")
            Dim fixedText As String = Await AnalyzerTestHost.ApplyFixAllInDocumentAsync(Analyzer, Provider, "
Imports System.Threading.Tasks
Public Class C
    Public Async Function RunAsync() As Task
        Await Task.Delay(1)
        Await Task.Delay(2)
        Await Task.Delay(3)
        Await Task.Delay(4).ConfigureAwait(True)
        Await Task.Delay(5).ConfigureAwait(False)
        Await Await GetNestedAsync()
    End Function
    Private Function GetNestedAsync() As Task(Of Task)
        Return Task.FromResult(Task.CompletedTask)
    End Function
End Class
", key).ConfigureAwait(True)

            AnalyzerTestHost.AssertTextEqual($"
Imports System.Threading.Tasks
Public Class C
    Public Async Function RunAsync() As Task
        Await Task.Delay(1).ConfigureAwait({value})
        Await Task.Delay(2).ConfigureAwait({value})
        Await Task.Delay(3).ConfigureAwait({value})
        Await Task.Delay(4).ConfigureAwait(True)
        Await Task.Delay(5).ConfigureAwait(False)
        Await (Await GetNestedAsync().ConfigureAwait({value})).ConfigureAwait({value})
    End Function
    Private Function GetNestedAsync() As Task(Of Task)
        Return Task.FromResult(Task.CompletedTask)
    End Function
End Class
", fixedText)
            Await AnalyzerTestHost.VerifyAnalyzerAsync(Analyzer, fixedText).ConfigureAwait(True)
        End Function

        ''' <summary>
        ''' Verifies that the behavior-preserving action is offered first for standard tasks on both target frameworks.
        ''' </summary>
        ''' <param name="targetNetFramework">
        ''' Whether to use .NET Framework 4.8 references.
        ''' </param>
        ''' <returns>
        ''' A task representing the asynchronous test.
        ''' </returns>
        <Theory>
        <InlineData(True)>
        <InlineData(False)>
        Public Async Function Fix_DefaultBehaviorIsOfferedFirst(targetNetFramework As Boolean) As Task
            Dim actions As List(Of CodeAction) = Await AnalyzerTestHost.GetRegisteredActionsAsync(Analyzer, Provider, "
Imports System.Threading.Tasks
Public Class C
    Public Async Function RunAsync() As Task
        Await Task.Delay(1)
    End Function
End Class
", targetNetFramework:=targetNetFramework).ConfigureAwait(True)
            Assert.Equal(2, actions.Count)
            Assert.Equal(ConfigureAwaitCodeFixProvider.TrueKey, actions(0).EquivalenceKey)
            Assert.Equal("Add '.ConfigureAwait(True)' (keeps the current behavior)", actions(0).Title)
            Assert.Equal(ConfigureAwaitCodeFixProvider.FalseKey, actions(1).EquivalenceKey)
            Assert.Equal("Add '.ConfigureAwait(False)'", actions(1).Title)
        End Function

        ''' <summary>
        ''' Verifies that custom awaitables do not claim that either Boolean value preserves behavior.
        ''' </summary>
        ''' <returns>
        ''' A task representing the asynchronous test.
        ''' </returns>
        <Fact>
        Public Async Function Fix_CustomAwaitableDoesNotClaimDefaultBehavior() As Task
            Dim actions As List(Of CodeAction) = Await AnalyzerTestHost.GetRegisteredActionsAsync(Analyzer, Provider, "
Imports System.Runtime.CompilerServices
Imports System.Threading.Tasks
Public Class C
    Public Function GetAwaiter() As TaskAwaiter(Of Integer)
        Return Task.FromResult(1).GetAwaiter()
    End Function
    Public Function ConfigureAwait(capture As Boolean) As Task(Of Integer)
        Return Task.FromResult(2)
    End Function
    Public Async Function RunAsync() As Task(Of Integer)
        Return Await Me
    End Function
End Class
").ConfigureAwait(True)
            Assert.Equal(2, actions.Count)
            Assert.Equal("Add '.ConfigureAwait(True)'", actions(0).Title)
            Assert.Equal("Add '.ConfigureAwait(False)'", actions(1).Title)
        End Function

        ''' <summary>
        ''' Verifies that Fix All uses the configured named argument and preserves already configured awaits.
        ''' </summary>
        ''' <param name="continueOnCapturedContext">
        ''' The Boolean value selected by the code action.
        ''' </param>
        ''' <returns>
        ''' A task representing the asynchronous test.
        ''' </returns>
        <Theory>
        <InlineData(True)>
        <InlineData(False)>
        Public Async Function FixAll_UsesNamedArgument(continueOnCapturedContext As Boolean) As Task
            Dim key As String = If(continueOnCapturedContext, ConfigureAwaitCodeFixProvider.TrueKey, ConfigureAwaitCodeFixProvider.FalseKey)
            Dim value As String = If(continueOnCapturedContext, "True", "False")
            Dim fixedText As String = Await AnalyzerTestHost.ApplyFixAllInDocumentAsync(Analyzer, Provider, "
Imports System.Threading.Tasks
Public Class C
    Public Async Function RunAsync() As Task
        Await Task.Delay(1)
        Await Task.Delay(2).ConfigureAwait(True)
        Await Task.Delay(3).ConfigureAwait(False)
        Await Task.Delay(4)
    End Function
End Class
", key, editorConfig:="devcase_analyzers.configure_await_named_argument = true", targetNetFramework:=True).ConfigureAwait(True)
            AnalyzerTestHost.AssertTextEqual($"
Imports System.Threading.Tasks
Public Class C
    Public Async Function RunAsync() As Task
        Await Task.Delay(1).ConfigureAwait(continueOnCapturedContext:={value})
        Await Task.Delay(2).ConfigureAwait(True)
        Await Task.Delay(3).ConfigureAwait(False)
        Await Task.Delay(4).ConfigureAwait(continueOnCapturedContext:={value})
    End Function
End Class
", fixedText)
            Await AnalyzerTestHost.VerifyAnalyzerAsync(Analyzer, fixedText, editorConfig:="devcase_analyzers.configure_await_named_argument = true", targetNetFramework:=True).ConfigureAwait(True)
        End Function

        ''' <summary>
        ''' Verifies the neutral diagnostic wording.
        ''' </summary>
        ''' <returns>
        ''' A task representing the asynchronous test.
        ''' </returns>
        <Fact>
        Public Async Function Message_RequestsExplicitConfiguration() As Task
            Dim diagnostics As ImmutableArray(Of Diagnostic) = Await AnalyzerTestHost.VerifyAnalyzerAsync(Analyzer, "
Imports System.Threading.Tasks
Public Class C
    Public Async Function RunAsync() As Task
        [|Await Task.Delay(1)|]
    End Function
End Class
").ConfigureAwait(True)
            Assert.Equal("Explicitly specify 'ConfigureAwait(True)' or 'ConfigureAwait(False)' for this awaited expression",
                         diagnostics(0).GetMessage(Globalization.CultureInfo.InvariantCulture))
        End Function

        ''' <summary>
        ''' Verifies both actions for ValueTask and constrained generic Task values.
        ''' </summary>
        ''' <param name="continueOnCapturedContext">
        ''' The Boolean value selected by the code action.
        ''' </param>
        ''' <returns>
        ''' A task representing the asynchronous test.
        ''' </returns>
        <Theory>
        <InlineData(True)>
        <InlineData(False)>
        Public Async Function Fix_ValueTaskAndConstrainedTask(continueOnCapturedContext As Boolean) As Task
            Dim key As String = If(continueOnCapturedContext, ConfigureAwaitCodeFixProvider.TrueKey, ConfigureAwaitCodeFixProvider.FalseKey)
            Dim value As String = If(continueOnCapturedContext, "True", "False")
            Await AnalyzerTestHost.VerifyCodeFixAsync(Analyzer, Provider, "
Imports System.Threading.Tasks
Public Class C
    Public Async Function RunAsync(Of T As Task)(work As T) As Task(Of Integer)
        Await work
        Await New ValueTask()
        Return Await New ValueTask(Of Integer)(1)
    End Function
End Class
", $"
Imports System.Threading.Tasks
Public Class C
    Public Async Function RunAsync(Of T As Task)(work As T) As Task(Of Integer)
        Await work.ConfigureAwait({value})
        Await (New ValueTask()).ConfigureAwait({value})
        Return Await (New ValueTask(Of Integer)(1)).ConfigureAwait({value})
    End Function
End Class
", equivalenceKey:=key).ConfigureAwait(True)
        End Function

        ''' <summary>
        ''' Verifies that Fix All preserves a forwarding custom ConfigureAwait method and uses its actual parameter name at other call sites.
        ''' </summary>
        ''' <param name="continueOnCapturedContext">
        ''' The Boolean value selected by the code action.
        ''' </param>
        ''' <returns>
        ''' A task representing the asynchronous test.
        ''' </returns>
        <Theory>
        <InlineData(True)>
        <InlineData(False)>
        Public Async Function FixAll_CustomAwaitablePreservesForwardingImplementation(continueOnCapturedContext As Boolean) As Task
            Dim key As String = If(continueOnCapturedContext, ConfigureAwaitCodeFixProvider.TrueKey, ConfigureAwaitCodeFixProvider.FalseKey)
            Dim value As String = If(continueOnCapturedContext, "True", "False")
            Dim fixedText As String = Await AnalyzerTestHost.ApplyFixAllInDocumentAsync(Analyzer, Provider, "
Imports System.Runtime.CompilerServices
Imports System.Threading.Tasks
Public Class C
    Public Function GetAwaiter() As TaskAwaiter(Of Integer)
        Return Task.FromResult(1).GetAwaiter()
    End Function
    Public Async Function ConfigureAwait(capture As Boolean) As Task(Of Integer)
        Return Await Me
    End Function
    Public Async Function RunAsync() As Task(Of Integer)
        Return Await Me
    End Function
End Class
", key, editorConfig:="devcase_analyzers.configure_await_named_argument = true").ConfigureAwait(True)
            AnalyzerTestHost.AssertTextEqual($"
Imports System.Runtime.CompilerServices
Imports System.Threading.Tasks
Public Class C
    Public Function GetAwaiter() As TaskAwaiter(Of Integer)
        Return Task.FromResult(1).GetAwaiter()
    End Function
    Public Async Function ConfigureAwait(capture As Boolean) As Task(Of Integer)
        Return Await Me
    End Function
    Public Async Function RunAsync() As Task(Of Integer)
        Return Await Me.ConfigureAwait(capture:={value})
    End Function
End Class
", fixedText)
            Await AnalyzerTestHost.VerifyAnalyzerAsync(Analyzer, fixedText, editorConfig:="devcase_analyzers.configure_await_named_argument = true").ConfigureAwait(True)
        End Function

        ''' <summary>
        ''' Verifies that neither action is offered when ConfigureAwait returns a non-awaitable value.
        ''' </summary>
        ''' <returns>
        ''' A task representing the asynchronous test.
        ''' </returns>
        <Fact>
        Public Async Function Fix_NotOfferedForNonAwaitableReplacement() As Task
            Dim actions As List(Of CodeAction) = Await AnalyzerTestHost.GetRegisteredActionsAsync(Analyzer, Provider, "
Imports System.Runtime.CompilerServices
Imports System.Threading.Tasks
Public Class C
    Public Function GetAwaiter() As TaskAwaiter(Of Integer)
        Return Task.FromResult(1).GetAwaiter()
    End Function
    Public Function ConfigureAwait(capture As Boolean) As Integer
        Return 1
    End Function
    Public Async Function RunAsync() As Task(Of Integer)
        Return Await Me
    End Function
End Class
").ConfigureAwait(True)
            Assert.Empty(actions)
        End Function

#End Region

    End Class

End Namespace

#End Region
