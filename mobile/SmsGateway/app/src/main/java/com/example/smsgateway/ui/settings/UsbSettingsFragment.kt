package com.example.smsgateway.ui.settings

import android.os.Bundle
import android.view.LayoutInflater
import android.view.View
import android.view.ViewGroup
import android.widget.Button
import android.widget.EditText
import android.widget.TextView
import android.widget.Toast
import androidx.core.widget.doAfterTextChanged
import androidx.fragment.app.Fragment
import androidx.fragment.app.activityViewModels
import androidx.lifecycle.lifecycleScope
import com.example.smsgateway.R
import kotlinx.coroutines.launch
import java.util.Locale

class UsbSettingsFragment : Fragment() {

    private val vm: SettingsViewModel by activityViewModels()

    override fun onCreateView(
        inflater: LayoutInflater, container: ViewGroup?, s: Bundle?
    ): View = inflater.inflate(R.layout.fragment_usb, container, false)

    override fun onViewCreated(v: View, s: Bundle?) {
        val etPort = v.findViewById<EditText>(R.id.etUsbPort)
        val etToken = v.findViewById<EditText>(R.id.etUsbToken)
        val tvStatus = v.findViewById<TextView>(R.id.tvUsbStatus)
        val cfg = vm.config.value
        etPort.setText(String.format(Locale.US, "%d", cfg.usbPort))
        etToken.setText(cfg.usbToken ?: "")

        // Update in-memory config as user edits port (NO auto-save yet)
        etPort.doAfterTextChanged { text ->
            text?.toString()?.toIntOrNull()?.let { p ->
                if (p in 1..65535) {
                    vm.update { it.copy(usbPort = p) }
                }
            }
        }

        etToken.doAfterTextChanged { text ->
            vm.update {
                it.copy(usbToken = text?.toString()?.takeIf { t -> t.isNotBlank() })
            }
        }

        v.findViewById<Button>(R.id.btnUsbTest).setOnClickListener {
            tvStatus.text = getString(R.string.status_formated, getString(vm.usbStatus.value))
            Toast.makeText(
                requireContext(),
                R.string.usb_test_triggered,
                Toast.LENGTH_SHORT
            ).show()
        }

        viewLifecycleOwner.lifecycleScope.launch {
            vm.usbStatus.collect {
                tvStatus.text = getString(R.string.status_formated, getString(it))
            }
        }
    }
}