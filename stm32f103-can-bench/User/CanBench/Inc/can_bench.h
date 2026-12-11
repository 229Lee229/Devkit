#ifndef CAN_BENCH_H
#define CAN_BENCH_H

#include <stdbool.h>
#include <stdint.h>

#define CAN_BENCH_COMMAND_ID          0x201U
#define CAN_BENCH_STATUS_ID           0x181U
#define CAN_BENCH_COMMAND_DLC         2U
#define CAN_BENCH_STATUS_DLC          4U
#define CAN_BENCH_STATUS_PERIOD_MS    100U
#define CAN_BENCH_COMMAND_TIMEOUT_MS  1500U
#define CAN_BENCH_BLINK_PHASE_MS      500U

#define CAN_BENCH_OUTPUT_LEFT         1U
#define CAN_BENCH_OUTPUT_RIGHT        2U

typedef enum
{
    CAN_BENCH_MODE_OFF = 0U,
    CAN_BENCH_MODE_LEFT = CAN_BENCH_OUTPUT_LEFT,
    CAN_BENCH_MODE_RIGHT = CAN_BENCH_OUTPUT_RIGHT,
    CAN_BENCH_MODE_HAZARD = CAN_BENCH_OUTPUT_LEFT | CAN_BENCH_OUTPUT_RIGHT
} can_bench_mode_t;

/* State owned by the caller. Use one owner to accept, update and read it. */
typedef struct
{
    uint32_t last_command_ms;
    uint32_t blink_phase_start_ms;
    can_bench_mode_t mode;
    uint8_t last_sequence;
    bool command_valid;
    bool blink_on;
} can_bench_t;

/* Start with both outputs off, no valid command and sequence zero. */
void can_bench_init(can_bench_t *bench);

/* Accept standard data frames [sequence, mode] only. A valid command
 * refreshes its timeout. A mode change starts the new blink phase on.
 * now_ms is a wrapping millisecond counter shared with can_bench_update(). */
bool can_bench_accept_command(can_bench_t *bench, uint32_t now_ms, uint32_t id,
                              bool extended, bool remote, uint8_t length,
                              const uint8_t *data);

/* Advance blinking and expire the command after 1500 ms. On expiry,
 * the outputs turn off and the last accepted sequence is retained. */
void can_bench_update(can_bench_t *bench, uint32_t now_ms);

/* Return the current CAN_BENCH_OUTPUT_* bit mask. */
uint8_t can_bench_outputs(const can_bench_t *bench);

/* Encode [actual mode, last sequence, flags, status counter]. Flags use
 * bit 0 for command validity, bit 1 for left, and bit 2 for right. */
void can_bench_encode_status(const can_bench_t *bench, uint8_t status_counter,
                             uint8_t data[CAN_BENCH_STATUS_DLC]);

#endif /* CAN_BENCH_H */
