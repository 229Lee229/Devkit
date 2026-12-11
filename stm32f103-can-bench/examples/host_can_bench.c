#include <assert.h>
#include <stdio.h>
#include <string.h>

#include "can_bench.h"

static void expect_status(const can_bench_t *bench, uint8_t counter,
                          const uint8_t expected[CAN_BENCH_STATUS_DLC])
{
    uint8_t actual[CAN_BENCH_STATUS_DLC];

    can_bench_encode_status(bench, counter, actual);
    assert(memcmp(actual, expected, sizeof(actual)) == 0);
}

static void send_command(can_bench_t *bench, uint32_t at_ms, uint8_t sequence,
                         can_bench_mode_t mode)
{
    const uint8_t data[CAN_BENCH_COMMAND_DLC] = {sequence, (uint8_t)mode};
    const bool accepted = can_bench_accept_command(
        bench, at_ms, CAN_BENCH_COMMAND_ID, false, false, sizeof(data), data);

    assert(accepted);
}

static void check_blink_and_timeout(void)
{
    can_bench_t bench;
    const uint8_t invalid_mode[CAN_BENCH_COMMAND_DLC] = {0xA2U, 0x04U};
    bool accepted;

    can_bench_init(&bench);
    expect_status(&bench, 0U, (const uint8_t[]){0U, 0U, 0U, 0U});

    send_command(&bench, 0U, 0xA0U, CAN_BENCH_MODE_LEFT);
    expect_status(&bench, 1U, (const uint8_t[]){1U, 0xA0U, 3U, 1U});

    /* Refresh the watchdog at 400 ms. Keep the phase started at 0 ms. */
    send_command(&bench, 400U, 0xA1U, CAN_BENCH_MODE_LEFT);
    can_bench_update(&bench, 500U);
    expect_status(&bench, 5U, (const uint8_t[]){1U, 0xA1U, 1U, 5U});
    can_bench_update(&bench, 1000U);
    expect_status(&bench, 10U, (const uint8_t[]){1U, 0xA1U, 3U, 10U});

    accepted = can_bench_accept_command(&bench, 1800U, CAN_BENCH_COMMAND_ID,
                                        false, false, sizeof(invalid_mode), invalid_mode);
    assert(!accepted);
    can_bench_update(&bench, 1899U);
    expect_status(&bench, 18U, (const uint8_t[]){1U, 0xA1U, 1U, 18U});

    can_bench_update(&bench, 1900U);
    expect_status(&bench, 19U, (const uint8_t[]){0U, 0xA1U, 0U, 19U});

    send_command(&bench, 2000U, 0xA3U, CAN_BENCH_MODE_RIGHT);
    expect_status(&bench, 20U, (const uint8_t[]){2U, 0xA3U, 5U, 20U});
    send_command(&bench, 2100U, 0xA4U, CAN_BENCH_MODE_OFF);
    expect_status(&bench, 21U, (const uint8_t[]){0U, 0xA4U, 1U, 21U});
}

static void check_tick_wrap(void)
{
    can_bench_t bench;
    const uint32_t start = UINT32_MAX - 100U;

    can_bench_init(&bench);
    send_command(&bench, start, 0xFFU, CAN_BENCH_MODE_HAZARD);
    expect_status(&bench, 0xFFU, (const uint8_t[]){3U, 0xFFU, 7U, 0xFFU});

    can_bench_update(&bench, start + 500U);
    expect_status(&bench, 0U, (const uint8_t[]){3U, 0xFFU, 1U, 0U});
    can_bench_update(&bench, start + 1500U);
    expect_status(&bench, 10U, (const uint8_t[]){0U, 0xFFU, 0U, 10U});
}

int main(void)
{
    check_blink_and_timeout();
    check_tick_wrap();
    puts("CAN bench host checks passed.");
    return 0;
}
