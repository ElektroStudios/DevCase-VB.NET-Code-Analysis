#Region " Option Statements "

Option Strict On
Option Explicit On
Option Infer Off

#End Region

#Region " Imports "

Imports System.Threading.Tasks

#End Region

#Region " DCA001 "

Namespace DCA_Rule_Testing

    ''' <summary>
    ''' DCA001: Await expression is missing ConfigureAwait.
    ''' </summary>
    '''
    ''' <remarks>
    ''' <para>
    ''' Expected: DCA001 (Warning) on the <c>Await</c> of <c>Task.Delay(1)</c>, which is not configured.
    ''' </para>
    ''' <para>
    ''' Equivalent to Microsoft CA2007 (Do not directly await a Task).
    ''' </para>
    ''' <para>
    ''' Code fixes (Ctrl+.): <c>Await Task.Delay(1).ConfigureAwait(True)</c> (keeps the current behavior)
    ''' or <c>Await Task.Delay(1).ConfigureAwait(False)</c>. Both support Fix All.
    ''' </para>
    ''' </remarks>
    Public NotInheritable Class DCA001

#Region " Constructors "

        ''' <summary>
        ''' Prevents a default instance of the <see cref="DCA001"/> class from being created.
        ''' </summary>
        Private Sub New()
        End Sub

#End Region

#Region " Members "

        ''' <summary>
        ''' Waits one millisecond.
        ''' </summary>
        '''
        ''' <returns>
        ''' A <see cref="Task"/> that represents the asynchronous operation.
        ''' </returns>
        Public Shared Async Function WaitAsync() As Task

            ' DCA001: the awaited task is not configured.
            Await Task.Delay(1)
        End Function

#End Region

    End Class

End Namespace

#End Region
