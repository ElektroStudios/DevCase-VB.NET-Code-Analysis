#Region " Option Statements "

Option Strict On
Option Explicit On
Option Infer Off

#End Region

#Region " Imports "

Imports System.Collections.Generic
Imports System.Collections.Immutable
Imports System.Composition
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks

Imports Microsoft.CodeAnalysis
Imports Microsoft.CodeAnalysis.CodeActions
Imports Microsoft.CodeAnalysis.CodeFixes
Imports Microsoft.CodeAnalysis.Text
Imports Microsoft.CodeAnalysis.VisualBasic
Imports Microsoft.CodeAnalysis.VisualBasic.Syntax

Imports DevCase.Core.Diagnostics.Dotnet.CodeAnalysis.Analyzers

#End Region

#Region " ConfigureAwaitCodeFixProvider "

Namespace DevCase.Core.Diagnostics.Dotnet.CodeAnalysis.CodeFixes

    ''' <summary>
    ''' Provides the code fixes for rule <see cref="DiagnosticIds.MissingConfigureAwait"/>: 
    ''' appends <c>.ConfigureAwait(True)</c> or <c>.ConfigureAwait(False)</c> to the awaited expression.
    ''' </summary>
    <ExportCodeFixProvider(LanguageNames.VisualBasic, Name:=NameOf(ConfigureAwaitCodeFixProvider)), [Shared]>
    Public NotInheritable Class ConfigureAwaitCodeFixProvider : Inherits CodeFixProvider

#Region " Constants "

        ''' <summary>
        ''' The equivalence key of the action that keeps context capture enabled.
        ''' </summary>
        Friend Const TrueKey As String = "ConfigureAwaitTrue"

        ''' <summary>
        ''' The equivalence key of the action that disables context capture.
        ''' </summary>
        Friend Const FalseKey As String = "ConfigureAwaitFalse"

        ''' <summary>
        ''' The Fix All provider, which also handles nested Await expressions in a single pass.
        ''' </summary>
        Private Shared ReadOnly FixAll As FixAllProvider = FixAllProvider.Create(AddressOf ConfigureAwaitCodeFixProvider.FixAllAsync)

#End Region

#Region " Properties "

        ''' <inheritdoc/>
        Public Overrides ReadOnly Property FixableDiagnosticIds As ImmutableArray(Of String)
            Get
                Return ImmutableArray.Create(DiagnosticIds.MissingConfigureAwait)
            End Get
        End Property

#End Region

#Region " Constructors "

        ''' <summary>
        ''' Initializes a new instance of the <see cref="ConfigureAwaitCodeFixProvider"/> class.
        ''' </summary>
        Public Sub New()
        End Sub

#End Region

#Region " Public Methods "

        ''' <inheritdoc/>
        Public Overrides Function GetFixAllProvider() As FixAllProvider

            Return ConfigureAwaitCodeFixProvider.FixAll
        End Function

        ''' <inheritdoc/>
        Public Overrides Async Function RegisterCodeFixesAsync(context As CodeFixContext) As Task

            Dim document As Document = context.Document
            Dim root As SyntaxNode = Await document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(False)
            Dim model As SemanticModel = Await document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(False)
            Dim includeNamedParameter As Boolean =
                DevCaseAnalyzerOptions.GetBoolean(document.Project.AnalyzerOptions.AnalyzerConfigOptionsProvider, root.SyntaxTree,
                                                  DevCaseAnalyzerOptions.ConfigureAwaitNamedArgumentKey, defaultValue:=False)

            For Each diagnostic As Diagnostic In context.Diagnostics
                Dim span As TextSpan = diagnostic.Location.SourceSpan
                Dim awaitExpression As AwaitExpressionSyntax = UtilCodeFix.FindNodeBySpan(Of AwaitExpressionSyntax)(root, span)
                Dim configuration As (Method As IMethodSymbol, ParameterName As String) =
                    Await ConfigureAwaitCodeFixProvider.GetConfigurationAsync(document, root, awaitExpression, includeNamedParameter, context.CancellationToken).ConfigureAwait(False)
                If configuration.Method Is Nothing Then
                    Continue For
                End If

                Dim trueTitle As String = "Add '.ConfigureAwait(True)'"
                Dim awaiterMethod As IMethodSymbol = model.GetAwaitExpressionInfo(awaitExpression, context.CancellationToken).GetAwaiterMethod
                If awaiterMethod IsNot Nothing AndAlso ConfigureAwaitCodeFixProvider.IsStandardTaskType(awaiterMethod.ContainingType, model.Compilation) AndAlso
                   SymbolEqualityComparer.Default.Equals(awaiterMethod.ContainingType, configuration.Method.ContainingType) Then
                    trueTitle &= " (keeps the current behavior)"
                End If

                Dim capturedParameterName As String = configuration.ParameterName
                context.RegisterCodeFix(
                    CodeAction.Create(trueTitle,
                                      Function(ct As CancellationToken) ConfigureAwaitCodeFixProvider.FixAsync(document, span, True, capturedParameterName, ct),
                                      equivalenceKey:=ConfigureAwaitCodeFixProvider.TrueKey),
                    diagnostic)
                context.RegisterCodeFix(
                    CodeAction.Create("Add '.ConfigureAwait(False)'",
                                      Function(ct As CancellationToken) ConfigureAwaitCodeFixProvider.FixAsync(document, span, False, capturedParameterName, ct),
                                      equivalenceKey:=ConfigureAwaitCodeFixProvider.FalseKey),
                    diagnostic)
            Next diagnostic
        End Function

#End Region

#Region " Friend Methods "

        ''' <summary>
        ''' Builds the configured awaited expression: <c>expr.ConfigureAwait(True)</c> or <c>expr.ConfigureAwait(False)</c>, 
        ''' parenthesizing <paramref name="awaitedExpression"/> when required.
        ''' </summary>
        '''
        ''' <param name="awaitedExpression">
        ''' The original awaited expression.
        ''' </param>
        '''
        ''' <param name="continueOnCapturedContext">
        ''' The Boolean value passed to ConfigureAwait.
        ''' </param>
        ''' 
        ''' <param name="parameterName">
        ''' The parameter name to emit, or <see langword="Nothing"/> for a positional argument.
        ''' </param>
        '''
        ''' <returns>
        ''' The new expression, carrying the trivia of <paramref name="awaitedExpression"/>.
        ''' </returns>
        '''
        ''' <exception cref="ArgumentNullException">
        ''' Thrown when <paramref name="awaitedExpression"/> is <see langword="Nothing"/>.
        ''' </exception>
        Friend Shared Function BuildConfiguredExpression(awaitedExpression As ExpressionSyntax, continueOnCapturedContext As Boolean,
                                                         parameterName As String) As ExpressionSyntax

            If awaitedExpression Is Nothing Then
                Throw New ArgumentNullException(NameOf(awaitedExpression))
            End If

            Dim cleanExpr As ExpressionSyntax = awaitedExpression.WithoutLeadingTrivia().WithoutTrailingTrivia()
            If UtilAnalyzerSyntax.RequiresParenthesesForMemberAccess(cleanExpr) Then
                cleanExpr = SyntaxFactory.ParenthesizedExpression(cleanExpr)
            End If

            Dim memberAccess As MemberAccessExpressionSyntax =
                SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                                                     cleanExpr,
                                                     SyntaxFactory.Token(SyntaxKind.DotToken),
                                                     SyntaxFactory.IdentifierName(UtilAnalyzerSyntax.ConfigureAwaitIdentifierName))

            Dim booleanLiteral As LiteralExpressionSyntax =
                SyntaxFactory.LiteralExpression(If(continueOnCapturedContext, SyntaxKind.TrueLiteralExpression, SyntaxKind.FalseLiteralExpression),
                                                SyntaxFactory.Token(If(continueOnCapturedContext, SyntaxKind.TrueKeyword, SyntaxKind.FalseKeyword)))

            Dim argument As ArgumentSyntax
            If parameterName IsNot Nothing Then
                Dim nameColonEq As NameColonEqualsSyntax =
                    SyntaxFactory.NameColonEquals(DirectCast(SyntaxFactory.ParseName(UtilAnalyzerSyntax.EscapeIdentifier(parameterName)), IdentifierNameSyntax))
                argument = SyntaxFactory.SimpleArgument(nameColonEq, booleanLiteral)
            Else
                argument = SyntaxFactory.SimpleArgument(booleanLiteral)
            End If

            Dim argumentList As ArgumentListSyntax =
                SyntaxFactory.ArgumentList(SyntaxFactory.SingletonSeparatedList(argument))

            Return SyntaxFactory.InvocationExpression(memberAccess, argumentList).
                                 WithLeadingTrivia(awaitedExpression.GetLeadingTrivia()).
                                 WithTrailingTrivia(awaitedExpression.GetTrailingTrivia())
        End Function

#End Region

#Region " Private Methods "

        ''' <summary>
        ''' Determines the valid configuration method and its optional argument name.
        ''' </summary>
        ''' <param name="document">
        ''' The original document.
        ''' </param>
        ''' <param name="root">
        ''' The original syntax root.
        ''' </param>
        ''' <param name="awaitExpression">
        ''' The original await expression.
        ''' </param>
        ''' <param name="includeNamedParameter">
        ''' Whether to use a named argument.
        ''' </param>
        ''' <param name="cancellationToken">
        ''' The token to monitor for cancellation requests.
        ''' </param>
        ''' <returns>
        ''' The method and parameter name; the method is <see langword="Nothing"/> if no safe fix is available.
        ''' </returns>
        Private Shared Async Function GetConfigurationAsync(document As Document, root As SyntaxNode, awaitExpression As AwaitExpressionSyntax,
                                                            includeNamedParameter As Boolean, cancellationToken As CancellationToken) As Task(Of (Method As IMethodSymbol, ParameterName As String))

            Dim method As IMethodSymbol = Await ConfigureAwaitCodeFixProvider.GetConfiguredMethodAsync(document, root, awaitExpression,
                                                                                                        Nothing, cancellationToken).ConfigureAwait(False)
            If method Is Nothing OrElse Not includeNamedParameter Then
                Return (method, Nothing)
            End If

            ' A named argument can select a different overload. Keep the positional form unless the same method binds.
            Dim parameterName As String = method.Parameters(0).Name
            Dim namedMethod As IMethodSymbol = Await ConfigureAwaitCodeFixProvider.GetConfiguredMethodAsync(document, root, awaitExpression,
                                                                                                             parameterName, cancellationToken).ConfigureAwait(False)
#Disable Warning IDE0046 ' Convert to conditional expression
            If namedMethod IsNot Nothing AndAlso
               String.Equals(method.OriginalDefinition.GetDocumentationCommentId(), namedMethod.OriginalDefinition.GetDocumentationCommentId(), StringComparison.Ordinal) AndAlso
               method.ContainingAssembly.Identity.Equals(namedMethod.ContainingAssembly.Identity) Then
                Return (namedMethod, parameterName)
            End If

            Return (method, Nothing)
#Enable Warning IDE0046 ' Convert to conditional expression
        End Function

        ''' <summary>
        ''' Applies the chosen Boolean value to every eligible Await in the document, including nested expressions.
        ''' </summary>
        ''' <param name="context">
        ''' The Fix All context.
        ''' </param>
        ''' <param name="document">
        ''' The document to fix.
        ''' </param>
        ''' <param name="diagnostics">
        ''' The diagnostics in the document.
        ''' </param>
        ''' <returns>
        ''' The fixed document.
        ''' </returns>
        Private Shared Async Function FixAllAsync(context As FixAllContext, document As Document, diagnostics As ImmutableArray(Of Diagnostic)) As Task(Of Document)

            Dim key As String = context.CodeActionEquivalenceKey
            If Not String.Equals(key, ConfigureAwaitCodeFixProvider.TrueKey, StringComparison.Ordinal) AndAlso
               Not String.Equals(key, ConfigureAwaitCodeFixProvider.FalseKey, StringComparison.Ordinal) Then
                Return document
            End If

            Dim continueOnCapturedContext As Boolean = String.Equals(key, ConfigureAwaitCodeFixProvider.TrueKey, StringComparison.Ordinal)
            Dim root As SyntaxNode = Await document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(False)
            Dim includeNamedParameter As Boolean =
                DevCaseAnalyzerOptions.GetBoolean(document.Project.AnalyzerOptions.AnalyzerConfigOptionsProvider, root.SyntaxTree,
                                                  DevCaseAnalyzerOptions.ConfigureAwaitNamedArgumentKey, defaultValue:=False)
            Dim configurations As New Dictionary(Of AwaitExpressionSyntax, String)()
            For Each diagnostic As Diagnostic In diagnostics
                Dim awaitExpression As AwaitExpressionSyntax = UtilCodeFix.FindNodeBySpan(Of AwaitExpressionSyntax)(root, diagnostic.Location.SourceSpan)
                Dim configuration As (Method As IMethodSymbol, ParameterName As String) =
                    Await ConfigureAwaitCodeFixProvider.GetConfigurationAsync(document, root, awaitExpression, includeNamedParameter, context.CancellationToken).ConfigureAwait(False)
                If configuration.Method IsNot Nothing Then
                    configurations(awaitExpression) = configuration.ParameterName
                End If
            Next diagnostic

            ' ReplaceNodes supplies the already-rewritten descendants for an outer Await.
            Dim fixedRoot As SyntaxNode = root.ReplaceNodes(configurations.Keys,
                Function(original As AwaitExpressionSyntax, rewritten As AwaitExpressionSyntax) rewritten.WithExpression(
                    ConfigureAwaitCodeFixProvider.BuildConfiguredExpression(rewritten.Expression, continueOnCapturedContext, configurations(original))))
            Return document.WithSyntaxRoot(fixedRoot)
        End Function

        ''' <summary>
        ''' Binds standard task replacements speculatively, and other replacements in a temporary document when full async context is needed.
        ''' Both Boolean constants have the same type and select the same overload.
        ''' </summary>
        ''' 
        ''' <param name="document">
        ''' The original document.
        ''' </param>
        ''' <param name="root">
        ''' The original syntax root.
        ''' </param>
        ''' <param name="awaitExpression">
        ''' The original await expression.
        ''' </param>
        ''' <param name="parameterName">
        ''' The named parameter, or <see langword="Nothing"/> for a positional argument.
        ''' </param>
        ''' <param name="cancellationToken">
        ''' The token to monitor for cancellation requests.
        ''' </param>
        ''' <returns>
        ''' The bound method, or <see langword="Nothing"/> if the replacement is unsafe.
        ''' </returns>
        Private Shared Async Function GetConfiguredMethodAsync(document As Document, root As SyntaxNode, awaitExpression As AwaitExpressionSyntax,
                                                               parameterName As String, cancellationToken As CancellationToken) As Task(Of IMethodSymbol)

            Dim expression As ExpressionSyntax = ConfigureAwaitCodeFixProvider.BuildConfiguredExpression(awaitExpression.Expression, True, parameterName)
            Dim model As SemanticModel = Await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(False)
            Dim speculativeMethod As IMethodSymbol = TryCast(UtilSpeculativeBinding.GetSymbol(model, awaitExpression.Expression.SpanStart, expression.ToString()), IMethodSymbol)
            Dim awaiterMethod As IMethodSymbol = model.GetAwaitExpressionInfo(awaitExpression, cancellationToken).GetAwaiterMethod
            If speculativeMethod IsNot Nothing AndAlso Not speculativeMethod.IsStatic AndAlso speculativeMethod.Parameters.Length = 1 AndAlso
               speculativeMethod.Parameters(0).Type.SpecialType = SpecialType.System_Boolean AndAlso awaiterMethod IsNot Nothing AndAlso
               ConfigureAwaitCodeFixProvider.IsStandardTaskType(speculativeMethod.ContainingType, model.Compilation) AndAlso
               SymbolEqualityComparer.Default.Equals(awaiterMethod.ContainingType, speculativeMethod.ContainingType) Then
                Return If(UtilSpeculativeBinding.ReferencesEnclosingMember(model, awaitExpression.Expression.SpanStart, speculativeMethod), Nothing, speculativeMethod)
            End If

            Dim annotation As New SyntaxAnnotation()
            Dim replacement As AwaitExpressionSyntax = awaitExpression.WithExpression(expression).WithAdditionalAnnotations(annotation)
            Dim candidate As Document = document.WithSyntaxRoot(root.ReplaceNode(awaitExpression, replacement))
            Dim candidateRoot As SyntaxNode = Await candidate.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(False)
            Dim candidateModel As SemanticModel = Await candidate.GetSemanticModelAsync(cancellationToken).ConfigureAwait(False)
            Dim candidateAwait As AwaitExpressionSyntax = DirectCast(candidateRoot.GetAnnotatedNodes(annotation).Single(), AwaitExpressionSyntax)
            Dim method As IMethodSymbol = TryCast(candidateModel.GetSymbolInfo(candidateAwait.Expression, cancellationToken).Symbol, IMethodSymbol)

            Dim originalResult As IMethodSymbol = model.GetAwaitExpressionInfo(awaitExpression, cancellationToken).GetResultMethod
            Dim candidateResult As IMethodSymbol = candidateModel.GetAwaitExpressionInfo(candidateAwait, cancellationToken).GetResultMethod
#Disable Warning IDE0046 ' Convert to conditional expression
            If method Is Nothing OrElse method.IsStatic OrElse method.Parameters.Length <> 1 OrElse
               method.Parameters(0).Type.SpecialType <> SpecialType.System_Boolean OrElse
               UtilSpeculativeBinding.ReferencesEnclosingMember(candidateModel, candidateAwait.Expression.SpanStart, method) OrElse
               originalResult Is Nothing OrElse candidateResult Is Nothing OrElse
               originalResult.ReturnsVoid <> candidateResult.ReturnsVoid OrElse
               Not String.Equals(originalResult.ReturnType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                                 candidateResult.ReturnType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), StringComparison.Ordinal) OrElse
               candidateModel.GetDiagnostics(candidateAwait.Span, cancellationToken).Any(Function(d As Diagnostic) d.Severity = DiagnosticSeverity.Error) Then
                Return Nothing
            End If

            Return method
#Enable Warning IDE0046 ' Convert to conditional expression
        End Function

        ''' <summary>
        ''' Determines whether a method is declared by a standard Task or ValueTask type.
        ''' </summary>
        ''' <param name="type">
        ''' The declaring type.
        ''' </param>
        ''' <param name="compilation">
        ''' The compilation containing the standard types.
        ''' </param>
        ''' <returns>
        ''' <see langword="True"/> for a standard task type; otherwise, <see langword="False"/>.
        ''' </returns>
        Private Shared Function IsStandardTaskType(type As INamedTypeSymbol, compilation As Compilation) As Boolean

            Dim definition As INamedTypeSymbol = type.OriginalDefinition
            Return SymbolEqualityComparer.Default.Equals(definition, compilation.GetTypeByMetadataName("System.Threading.Tasks.Task")) OrElse
                   SymbolEqualityComparer.Default.Equals(definition, compilation.GetTypeByMetadataName("System.Threading.Tasks.Task`1")) OrElse
                   SymbolEqualityComparer.Default.Equals(definition, compilation.GetTypeByMetadataName("System.Threading.Tasks.ValueTask")) OrElse
                   SymbolEqualityComparer.Default.Equals(definition, compilation.GetTypeByMetadataName("System.Threading.Tasks.ValueTask`1"))
        End Function

        ''' <summary>
        ''' Applies the fix to the <see langword="Await"/> expression located at the specified span.
        ''' </summary>
        '''
        ''' <param name="document">
        ''' The document to fix.
        ''' </param>
        '''
        ''' <param name="span">
        ''' The diagnostic span.
        ''' </param>
        '''
        ''' <param name="continueOnCapturedContext">
        ''' The Boolean value selected by the code action.
        ''' </param>
        ''' 
        ''' <param name="parameterName">
        ''' The parameter name to emit, or <see langword="Nothing"/> for a positional argument.
        ''' </param>
        ''' 
        ''' <param name="cancellationToken">
        ''' The token to monitor for cancellation requests.
        ''' </param>
        '''
        ''' <returns>
        ''' The fixed document.
        ''' </returns>
        Private Shared Async Function FixAsync(document As Document, span As TextSpan, continueOnCapturedContext As Boolean,
                                              parameterName As String, cancellationToken As CancellationToken) As Task(Of Document)

            Dim root As SyntaxNode = Await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(False)
            Dim awaitExpression As AwaitExpressionSyntax = UtilCodeFix.FindNodeBySpan(Of AwaitExpressionSyntax)(root, span)

            Dim newExpression As ExpressionSyntax = ConfigureAwaitCodeFixProvider.BuildConfiguredExpression(awaitExpression.Expression, continueOnCapturedContext, parameterName)
            Dim newAwait As AwaitExpressionSyntax = awaitExpression.WithExpression(newExpression)
            Return document.WithSyntaxRoot(root.ReplaceNode(awaitExpression, newAwait))
        End Function

#End Region

    End Class

End Namespace

#End Region
