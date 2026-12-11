#include "can_bench.h"

#include <stddef.h>

void can_bench_init(can_bench_t *bench)
{
    const can_bench_t initial = {0};

    *bench = initial;
}

bool can_bench_accept_command(can_bench_t *bench, uint32_t now_ms, uint32_t id,
                              bool extended, bool remote, uint8_t length,
                              const uint8_t *data)
{
    can_bench_mode_t requested_mode;

    if (id != CAN_BENCH_COMMAND_ID || extended || remote ||
        length != CAN_BENCH_COMMAND_DLC || data == NULL ||
        data[1] > CAN_BENCH_MODE_HAZARD)
    {
        return false;
    }

    can_bench_update(bench, now_ms);
    requested_mode = (can_bench_mode_t)data[1];
    if (requested_mode != bench->mode)
    {
        bench->mode = requested_mode;
        bench->blink_phase_start_ms = now_ms;
        bench->blink_on = requested_mode != CAN_BENCH_MODE_OFF;
    }

    bench->last_command_ms = now_ms;
    bench->last_sequence = data[0];
    bench->command_valid = true;
    return true;
}

void can_bench_update(can_bench_t *bench, uint32_t now_ms)
{
    uint32_t phase_count;

    if (!bench->command_valid)
    {
        return;
    }
    if ((uint32_t)(now_ms - bench->last_command_ms) >= CAN_BENCH_COMMAND_TIMEOUT_MS)
    {
        bench->mode = CAN_BENCH_MODE_OFF;
        bench->command_valid = false;
        bench->blink_on = false;
        return;
    }
    if (bench->mode == CAN_BENCH_MODE_OFF)
    {
        return;
    }

    phase_count = (uint32_t)(now_ms - bench->blink_phase_start_ms) /
                  CAN_BENCH_BLINK_PHASE_MS;
    bench->blink_phase_start_ms += phase_count * CAN_BENCH_BLINK_PHASE_MS;
    if ((phase_count & 1U) != 0U)
    {
        bench->blink_on = !bench->blink_on;
    }
}

uint8_t can_bench_outputs(const can_bench_t *bench)
{
    return bench->blink_on ? (uint8_t)bench->mode : 0U;
}

void can_bench_encode_status(const can_bench_t *bench, uint8_t status_counter,
                             uint8_t data[CAN_BENCH_STATUS_DLC])
{
    const uint8_t validity = bench->command_valid ? 1U : 0U;

    data[0] = (uint8_t)bench->mode;
    data[1] = bench->last_sequence;
    data[2] = (uint8_t)(validity | (can_bench_outputs(bench) << 1));
    data[3] = status_counter;
}
