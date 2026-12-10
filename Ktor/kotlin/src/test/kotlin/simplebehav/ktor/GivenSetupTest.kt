package simplebehav.ktor

import io.ktor.client.HttpClient
import io.ktor.client.request.get
import io.ktor.client.statement.bodyAsText
import io.ktor.server.response.respondText
import io.ktor.server.routing.get
import io.ktor.server.routing.routing
import java.nio.file.Files
import java.util.concurrent.atomic.AtomicInteger
import kotlin.test.Test
import kotlin.test.assertContains
import kotlin.test.assertEquals
import kotlin.test.assertFailsWith
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.yield
import simplebehav.Assertion
import simplebehav.Setup
import simplebehav.SetupContext
import simplebehav.Spec
import simplebehav.setup

class GivenSetupTest {
    @Test
    fun givenSetupRunsOnceBeforeTheHttpRequest() = runBlocking {
        val inventory = AtomicInteger()
        var setupCalls = 0
        val artifacts = Files.createTempDirectory("simplebehav-ktor-given")
        val builder = KtorBuilder {
            routing {
                get("/inventory") { call.respondText(inventory.get().toString()) }
            }
        }
        try {
            builder.initialize()
            Spec.configure(builder, artifacts.toString(), "ktor-given")
            var body = ""
            Spec.scenario("Customer checks available inventory")
                .given(setup("three items are in stock") {
                    yield()
                    setupCalls++
                    inventory.set(3)
                })
                .When<HttpClient>("customer checks inventory") { client ->
                    body = client.get("${builder.baseUrl}/inventory").bodyAsText()
                }
                .then("three items are available", object : Assertion {
                    override val label = "three items are available"

                    override suspend fun run(context: SetupContext) {
                        assertEquals("3", body)
                        assertEquals(1, setupCalls)
                    }
                })
                .run()
        } finally {
            builder.dispose()
            artifacts.toFile().deleteRecursively()
        }
    }

    @Test
    fun unsupportedSetupIsRejected() = runBlocking {
        val builder = KtorBuilder {}
        val error = assertFailsWith<IllegalArgumentException> {
            builder.apply(builder.createContext(), object : Setup {
                override val label = "unsupported inventory setup"
            })
        }
        assertContains(error.message.orEmpty(), "unsupported inventory setup")
    }
}
