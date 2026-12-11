#ifndef CAN_BENCH_TASK_H
#define CAN_BENCH_TASK_H

#include <stdint.h>

typedef enum
{
    CAN_BENCH_TASK_IDLE,
    CAN_BENCH_TASK_SELF_TEST,
    CAN_BENCH_TASK_LOOPBACK_FAILED,
    CAN_BENCH_TASK_NORMAL_INIT_FAILED,
    CAN_BENCH_TASK_THREAD_FAILED,
    CAN_BENCH_TASK_RUNNING
} can_bench_task_state_t;

typedef struct
{
    can_bench_task_state_t state;
    uint32_t startup_hal_status;
    uint32_t rx_accepted;
    uint32_t rx_rejected;
    uint32_t rx_errors;
    uint32_t rx_overrun_events;
    uint32_t tx_enqueued;
    uint32_t tx_busy;
    uint32_t tx_errors;
    uint32_t tx_dropped_slots;
    uint32_t bus_off;
} can_bench_task_stats_t;

/* Live SWD diagnostics. Enqueue counts submissions, with no bus ACK result. */
extern volatile can_bench_task_stats_t g_can_bench_task_stats;

/* Start from main after GPIO init. Wait for the internal self-test and normal CAN init. */
int can_bench_task_start(void);

#endif /* CAN_BENCH_TASK_H */
