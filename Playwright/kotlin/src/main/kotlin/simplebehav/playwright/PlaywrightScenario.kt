package simplebehav.playwright

import org.junit.jupiter.api.extension.BeforeEachCallback
import org.junit.jupiter.api.extension.ExtendWith
import org.junit.jupiter.api.extension.ExtensionContext
import org.junit.jupiter.api.extension.ParameterContext
import org.junit.jupiter.api.extension.ParameterResolver
import simplebehav.GivenToken
import simplebehav.Spec

/**
 * Request a [Spec] parameter in each test method. Implement [ScenarioDefaults]
 * on the test class to pre-fill every scenario.
 */
@Target(AnnotationTarget.CLASS)
@ExtendWith(PlaywrightScenarioExtension::class)
annotation class PlaywrightScenario

interface ScenarioDefaults {
    fun configure(token: GivenToken): GivenToken
}

class PlaywrightScenarioExtension : BeforeEachCallback, ParameterResolver {
    override fun beforeEach(context: ExtensionContext) {
        val session = PlaywrightSession.fromEnvironment()
        val store = context.getStore(namespace)
        store.put("session", ExtensionContext.Store.CloseableResource(session::close))

        val testClass = context.requiredTestClass
        val defaults = context.requiredTestInstance as? ScenarioDefaults
        val spec = Spec(
            builder = PlaywrightBuilder(session.newPage()),
            outDir = System.getenv("SIMPLEBEHAV_ARTIFACTS") ?: "artifacts",
            projectName = testClass.simpleName,
            testName = context.requiredTestMethod.name,
            testClass = testClass.kotlin,
            configureScenario = defaults?.let { it::configure },
        )
        store.put("spec", spec)
    }

    override fun supportsParameter(parameterContext: ParameterContext, extensionContext: ExtensionContext): Boolean =
        parameterContext.parameter.type == Spec::class.java && extensionContext.testMethod.isPresent

    override fun resolveParameter(parameterContext: ParameterContext, extensionContext: ExtensionContext): Spec =
        extensionContext.getStore(namespace).get("spec", Spec::class.java)

    private companion object {
        val namespace = ExtensionContext.Namespace.create(PlaywrightScenarioExtension::class.java)
    }
}
