/*
 * Module: command.h
 * Target: ATmega328P
 *
 * Description:
 * Desktop command parser interface.
 */

#ifndef COMMAND_H
#define COMMAND_H

#include <stdint.h>


// ============================================
// COMMAND REQUEST STRUCTURE
// ============================================

typedef struct
{
    uint16_t sample_count;

    uint32_t scan_duration_us;

} command_request_t;


// ============================================
// COMMAND STATUS
// ============================================

typedef enum
{
    COMMAND_STATUS_NONE = 0,

    COMMAND_STATUS_CAPTURE_REQUEST,

    COMMAND_STATUS_PACKET_REQUEST,

    COMMAND_STATUS_INVALID_FORMAT,

    COMMAND_STATUS_UNKNOWN_COMMAND,

    COMMAND_STATUS_LINE_TOO_LONG,

    COMMAND_STATUS_INVALID_ARGUMENT

} command_status_t;


// ============================================
// FUNCTION DECLARATIONS
// ============================================

/*
 * Reset command parser.
 */
void command_init(void);


/*
 * Process received UART bytes.
 *
 * Returns:
 * COMMAND_STATUS_NONE:
 * No complete command available.
 *
 * COMMAND_STATUS_CAPTURE_REQUEST:
 * Valid CAPTURE command received.
 *
 * Other values:
 * Invalid or unsupported command.
 */
command_status_t command_process(
    command_request_t *request
);

#endif