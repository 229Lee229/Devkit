#include "can_bench_task.h"

#include <rtthread.h>

#include "board_can.h"
#include "board_led.h"
#include "can_bench.h"

#if RT_TICK_PER_SECOND != 1000
#error "The CAN bench task needs a 1 ms RT-Thread tick."
#endif

#define CAN_BENCH_BITRATE             500000U
#define CAN_BENCH_THREAD_STACK_BYTES   1536U
#define CAN_BENCH_THREAD_PRIORITY       10U
#define CAN_BENCH_THREAD_TIME_SLICE      10U
#define CAN_BENCH_LOOPBACK_TIMEOUT_MS    20U
#define CAN_BENCH_RX_BUDGET               8U
#define CAN_BENCH_TX_RETRY_MS            20U

static rt_thread_t s_worker;
static struct rt_semaphore s_startup_done;

volatile can_bench_task_stats_t g_can_bench_task_stats;

static uint32_t can_bench_now_ms(void)
{
    return (uint32_t)rt_tick_get();
}

static void set_rgb_outputs(uint8_t outputs)
{
    /* Use the BSP labels. Check the actual LED colors on the board. */
    board_led_rgb_write(BOARD_RGB_RED, (outputs & CAN_BENCH_OUTPUT_LEFT) != 0U);
    board_led_rgb_write(BOARD_RGB_GREEN, (outputs & CAN_BENCH_OUTPUT_RIGHT) != 0U);
}

static HAL_StatusTypeDef can_bench_loopback_self_test(void)
{
    const board_can_frame_t sent = {
        .id = CAN_BENCH_COMMAND_ID,
        .length = CAN_BENCH_COMMAND_DLC,
        .data = {0xA5U, 0x01U}
    };
    board_can_frame_t received;
    HAL_StatusTypeDef status;
    HAL_StatusTypeDef deinit_status;
    uint32_t start;

    status = board_can_init(CAN_BENCH_BITRATE, true);
    if (status != HAL_OK)
    {
        return status;
    }

    status = board_can_tx_enqueue(&sent);
    if (status == HAL_OK)
    {
        start = can_bench_now_ms();
        do
        {
            status = board_can_try_receive(&received);
            if (status != HAL_BUSY)
            {
                break;
            }
            (void)rt_thread_delay(1U);
        } while (can_bench_now_ms() - start < CAN_BENCH_LOOPBACK_TIMEOUT_MS);

        if (status == HAL_BUSY)
        {
            status = HAL_TIMEOUT;
        }
        else if (status == HAL_OK && (received.id != sent.id || received.extended ||
                 received.remote || received.length != sent.length ||
                 received.data[0] != sent.data[0] || received.data[1] != sent.data[1]))
        {
            status = HAL_ERROR;
        }
    }

    deinit_status = board_can_deinit();
    return status == HAL_OK ? deinit_status : status;
}

static void receive_commands(can_bench_t *bench)
{
    board_can_frame_t frame;
    unsigned int index;

    for (index = 0U; index < CAN_BENCH_RX_BUDGET; ++index)
    {
        HAL_StatusTypeDef status = board_can_try_receive(&frame);
        if (status != HAL_OK)
        {
            if (status != HAL_BUSY)
            {
                ++g_can_bench_task_stats.rx_errors;
            }
            return;
        }

        if (can_bench_accept_command(bench, can_bench_now_ms(), frame.id,
                                     frame.extended, frame.remote, frame.length, frame.data))
        {
            ++g_can_bench_task_stats.rx_accepted;
        }
        else
        {
            ++g_can_bench_task_stats.rx_rejected;
        }
    }
}

static void observe_can_status(void)
{
    board_can_status_t status;

    if (board_can_get_status(&status) == HAL_OK)
    {
        g_can_bench_task_stats.bus_off = status.bus_off;
        if (status.rx_overrun)
        {
            /* One sticky flag can represent several lost frames. */
            ++g_can_bench_task_stats.rx_overrun_events;
            (void)board_can_clear_rx_overrun();
        }
    }
}

static void run_can_bench(can_bench_t *bench)
{
    board_can_frame_t status_frame = {
        .id = CAN_BENCH_STATUS_ID,
        .length = CAN_BENCH_STATUS_DLC
    };
    uint32_t last_status_slot = can_bench_now_ms() - CAN_BENCH_STATUS_PERIOD_MS;
    uint8_t counter = UINT8_MAX;
    uint8_t applied_outputs = 0U;
    bool pending = false;

    while (true)
    {
        uint32_t now;
        uint32_t elapsed_slots;
        uint8_t outputs;

        receive_commands(bench);
        now = can_bench_now_ms();
        can_bench_update(bench, now);
        outputs = can_bench_outputs(bench);
        if (outputs != applied_outputs)
        {
            set_rgb_outputs(outputs);
            applied_outputs = outputs;
        }

        elapsed_slots = (now - last_status_slot) / CAN_BENCH_STATUS_PERIOD_MS;
        if (elapsed_slots != 0U)
        {
            /* Keep only the latest slot. The counter exposes skipped slots. */
            g_can_bench_task_stats.tx_dropped_slots += elapsed_slots - 1U;
            if (pending)
            {
                ++g_can_bench_task_stats.tx_dropped_slots;
            }
            last_status_slot += elapsed_slots * CAN_BENCH_STATUS_PERIOD_MS;
            counter = (uint8_t)(counter + elapsed_slots);
            pending = true;
            observe_can_status();
        }

        if (pending)
        {
            if (now - last_status_slot < CAN_BENCH_TX_RETRY_MS)
            {
                HAL_StatusTypeDef status;
                can_bench_encode_status(bench, counter, status_frame.data);
                status = board_can_tx_enqueue(&status_frame);
                if (status == HAL_OK)
                {
                    ++g_can_bench_task_stats.tx_enqueued;
                    pending = false;
                }
                else if (status == HAL_BUSY)
                {
                    ++g_can_bench_task_stats.tx_busy;
                }
                else
                {
                    ++g_can_bench_task_stats.tx_errors;
                    ++g_can_bench_task_stats.tx_dropped_slots;
                    pending = false;
                }
            }
            else
            {
                ++g_can_bench_task_stats.tx_dropped_slots;
                pending = false;
            }
        }

        (void)rt_thread_delay(1U);
    }
}

static void can_bench_worker(void *parameter)
{
    can_bench_t bench;
    HAL_StatusTypeDef status;

    RT_UNUSED(parameter);
    set_rgb_outputs(0U);
    can_bench_init(&bench);

    g_can_bench_task_stats.state = CAN_BENCH_TASK_SELF_TEST;
    status = can_bench_loopback_self_test();
    if (status == HAL_OK)
    {
        status = board_can_init(CAN_BENCH_BITRATE, false);
        g_can_bench_task_stats.state = status == HAL_OK ? CAN_BENCH_TASK_RUNNING :
                                                           CAN_BENCH_TASK_NORMAL_INIT_FAILED;
    }
    else
    {
        g_can_bench_task_stats.state = CAN_BENCH_TASK_LOOPBACK_FAILED;
    }
    g_can_bench_task_stats.startup_hal_status = (uint32_t)status;
    (void)rt_sem_release(&s_startup_done);

    if (status == HAL_OK)
    {
        run_can_bench(&bench);
    }
}

int can_bench_task_start(void)
{
    rt_err_t result;

    if (s_worker != RT_NULL)
    {
        return 0;
    }
    if (rt_sem_init(&s_startup_done, "can_boot", 0U, RT_IPC_FLAG_PRIO) != RT_EOK)
    {
        g_can_bench_task_stats.state = CAN_BENCH_TASK_THREAD_FAILED;
        return -1;
    }

    s_worker = rt_thread_create("can_bench", can_bench_worker, RT_NULL,
                                CAN_BENCH_THREAD_STACK_BYTES, CAN_BENCH_THREAD_PRIORITY,
                                CAN_BENCH_THREAD_TIME_SLICE);
    if (s_worker == RT_NULL || rt_thread_startup(s_worker) != RT_EOK)
    {
        if (s_worker != RT_NULL)
        {
            (void)rt_thread_delete(s_worker);
            s_worker = RT_NULL;
        }
        (void)rt_sem_detach(&s_startup_done);
        g_can_bench_task_stats.state = CAN_BENCH_TASK_THREAD_FAILED;
        return -1;
    }

    result = rt_sem_take(&s_startup_done, RT_WAITING_FOREVER);
    (void)rt_sem_detach(&s_startup_done);
    if (result != RT_EOK || g_can_bench_task_stats.state != CAN_BENCH_TASK_RUNNING)
    {
        s_worker = RT_NULL;
        return -1;
    }
    return 0;
}
