/*
 *
 * Description:
 * Main program.
 *
 * Coordinates:
 * UART
 * Command processing
 * Acquisition controller
 *
 * ADC sampling itself is handled by hardware
 * and the ADC conversion-complete interrupt.
 */

#include <avr/interrupt.h>
#include <stdint.h>

#include "project_config.h"
#include "uart.h"
#include "command.h"
#include "acquisition.h"
#include "packet.h"


// ============================================
// PRINT UNSIGNED INTEGER THROUGH UART
// ============================================

/*
 * Convert uint32_t into decimal ASCII characters.
 *
 * This avoids using printf/sprintf, which can
 * significantly increase AVR Flash usage.
 */

static void uart_print_uint32(uint32_t value)
{
    char digits[10];

    uint8_t position = 0;


    if (value == 0)
    {
        uart_transmit('0');

        return;
    }


    /*
     * Extract digits in reverse order.
     */
    while (value > 0)
    {
        digits[position] = (char)('0' + (value % 10UL));

        position++;

        value /= 10UL;
    }


    /*
     * Transmit digits in the correct order.
     */
    while (position > 0)
    {
        position--;

        uart_transmit((uint8_t)digits[position]);
    }
}


// ============================================
// REPORT ACQUISITION ERRORS
// ============================================

static void report_acquisition_error(
    acquisition_status_t status)
{
    switch (status)
    {
        case ACQUISITION_STATUS_BUSY:

            uart_print("ERR:ACQUISITION_BUSY\r\n");

            break;


        case ACQUISITION_STATUS_INVALID_CONFIGURATION:

            uart_print("ERR:INVALID_CONFIGURATION\r\n");

            break;


        case ACQUISITION_STATUS_TIMER_ERROR:

            uart_print("ERR:TIMER_CONFIGURATION\r\n");

            break;


        case ACQUISITION_STATUS_ADC_ERROR:

            uart_print("ERR:ADC_INITIALIZATION\r\n");

            break;


        default:

            uart_print("ERR:UNKNOWN_ACQUISITION_ERROR\r\n");

            break;
    }
}


// ============================================
// MAIN FUNCTION
// ============================================

int main(void)
{
    // ========================================
    // INITIALIZATION
    // ========================================

    uart_init();

    acquisition_init();

    command_init();


    /*
     * Enable global interrupts.
     *
     * USART and ADC hardware interrupts
     * can now execute.
     */
    sei();


    uart_print("OSCILLOSCOPE READY\r\n");


    // ========================================
    // APPLICATION VARIABLES
    // ========================================

    command_request_t request;

    uint8_t completion_reported = 0;

    /*
    * Packet sequence number.
    *
    * Incremented after every successfully transmitted
    * capture packet.
    */
    uint16_t packet_sequence = 0;


    // ========================================
    // MAIN EXECUTION LOOP
    // ========================================

    while (1)
    {
        /*
         * STEP 1:
         * Monitor acquisition completion.
         */
        acquisition_process();


        /*
         * STEP 2:
         * Process available UART commands.
         *
         * The command parser reads bytes
         * from the UART circular buffer.
         */
        command_status_t command_status =
            command_process(&request);


        // ====================================
        // HANDLE CAPTURE REQUEST
        // ====================================

        if (command_status == COMMAND_STATUS_CAPTURE_REQUEST)
        {
            /*
             * Start a new acquisition using
             * the requested parameters.
             */
            acquisition_status_t acquisition_status =
                acquisition_start(
                    request.sample_count,
                    request.scan_duration_us
                );


            if (acquisition_status == ACQUISITION_STATUS_OK)
            {
                completion_reported = 0;

                uart_print("ACQ:STARTED\r\n");
            }
            else
            {
                report_acquisition_error(acquisition_status);
            }
        }

       

// ========================================
// HANDLE BINARY PACKET REQUEST
// ========================================

else if (command_status == COMMAND_STATUS_PACKET_REQUEST)
{
    /*
     * Only transmit a completed capture.
     */
    if (acquisition_get_state() != ACQUISITION_COMPLETE)
    {
        uart_print("ERR:NO_COMPLETED_CAPTURE\r\n");
    }
    else
    {
        /*
         * Send the binary packet.
         *
         * IMPORTANT:
         * Do not print ASCII success messages after
         * a successful packet. The receiver expects
         * the binary frame.
         */
        packet_status_t packet_status =
            packet_send_capture(packet_sequence);

        if (packet_status == PACKET_STATUS_OK)
        {
            packet_sequence++;
        }
        else if (packet_status == PACKET_STATUS_NO_SAMPLES)
        {
            uart_print("ERR:PACKET_NO_SAMPLES\r\n");
        }
        else if (packet_status == PACKET_STATUS_INVALID_INTERVAL)
        {
            uart_print("ERR:PACKET_INVALID_INTERVAL\r\n");
        }
        else
        {
            uart_print("ERR:PACKET_READ_FAILED\r\n");
        }
    }
}


        // ====================================
        // HANDLE INVALID COMMANDS
        // ====================================

        else if (command_status == COMMAND_STATUS_INVALID_FORMAT)
        {
            uart_print("ERR:INVALID_COMMAND_FORMAT\r\n");
        }

        else if (command_status == COMMAND_STATUS_UNKNOWN_COMMAND)
        {
            uart_print("ERR:UNKNOWN_COMMAND\r\n");
        }

        else if (command_status == COMMAND_STATUS_LINE_TOO_LONG)
        {
            uart_print("ERR:COMMAND_TOO_LONG\r\n");
        }

        else if (command_status == COMMAND_STATUS_INVALID_ARGUMENT)
        {
            uart_print("ERR:INVALID_COMMAND_ARGUMENT\r\n");
        }


        // ====================================
        // REPORT ACQUISITION COMPLETION
        // ====================================

        /*
         * Report only once after each capture.
         */
        if (acquisition_get_state() == ACQUISITION_COMPLETE &&
            !completion_reported)
        {
            uint16_t captured_samples =
                acquisition_get_sample_count();


            uart_print("ACQ:COMPLETE,SAMPLES=");

            uart_print_uint32(captured_samples);

            uart_print("\r\n");


            completion_reported = 1;
        }
    }

    return 0;
}